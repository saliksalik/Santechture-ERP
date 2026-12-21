using System.Net;
using System.Net.Http.Json;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Santechture.Modules.Iam.Contracts;
using Santechture.Modules.Iam.Entities;
using Santechture.Modules.Iam.Security;
using Santechture.Shared.Errors;
using Xunit;

namespace Santechture.Tests.Integration;

[Collection("api")]
public sealed class IamMfaTests(ApiFixture fixture)
{
    [Fact]
    public async Task Mfa_enrollment_challenge_recovery_codes_and_step_up_flow()
    {
        var user = await TestApi.CreateUserAsync(fixture, administrator: true, fullName: "MFA Test Admin");
        try
        {
            var loginResponse = await TestApi.SendAsync(fixture, HttpMethod.Post, "/api/v1/auth/login", body: new LoginRequest(user.Email, TestApi.Password));
            loginResponse.StatusCode.Should().Be(HttpStatusCode.OK);
            var login = (await loginResponse.Content.ReadFromJsonAsync<TokenResponse>())!;
            login.MfaEnrollmentRequired.Should().BeTrue();
            TestApi.DecodeJwtPayload(login.AccessToken).GetProperty("role").EnumerateArray()
                .Select(e => e.GetString()).Should().Contain("Administrator");

            var enrollResponse = await TestApi.SendAsync(fixture, HttpMethod.Post, "/api/v1/auth/mfa/enroll", login.AccessToken);
            enrollResponse.StatusCode.Should().Be(HttpStatusCode.OK);
            var enrollment = (await enrollResponse.Content.ReadFromJsonAsync<MfaEnrollResponse>())!;
            enrollment.Secret.Should().NotBeNullOrWhiteSpace();
            enrollment.ProvisioningUri.Should().StartWith("otpauth://totp/").And.Contain($"secret={enrollment.Secret}");

            await fixture.WithDbAsync(async (db, _) =>
            {
                var stored = await db.Set<MfaSecret>().SingleAsync(m => m.UserId == user.Id);
                stored.SecretEncrypted.Should().NotBe(enrollment.Secret).And.NotContain(enrollment.Secret);
                stored.ConfirmedAt.Should().BeNull();
                return 0;
            });

            var badConfirm = await TestApi.SendAsync(
                fixture,
                HttpMethod.Post,
                "/api/v1/auth/mfa/confirm",
                login.AccessToken,
                new MfaConfirmRequest("000000"));
            badConfirm.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            TestApi.ShouldBeProblem(await TestApi.ReadProblemAsync(badConfirm), ErrorCodes.MfaInvalid, 400);

            var confirmResponse = await TestApi.SendAsync(
                fixture,
                HttpMethod.Post,
                "/api/v1/auth/mfa/confirm",
                login.AccessToken,
                new MfaConfirmRequest(TestApi.Totp(enrollment.Secret)));
            confirmResponse.StatusCode.Should().Be(HttpStatusCode.OK);
            var confirmation = (await confirmResponse.Content.ReadFromJsonAsync<MfaConfirmResponse>())!;
            confirmation.RecoveryCodes.Should().HaveCount(8);
            confirmation.RecoveryCodes.Should().OnlyContain(code => code.Length == 9 && code[4] == '-');

            await fixture.WithDbAsync(async (db, _) =>
            {
                var stored = await db.Set<MfaSecret>().SingleAsync(m => m.UserId == user.Id);
                stored.ConfirmedAt.Should().NotBeNull();
                stored.RecoveryCodeHashes.Should().NotContain(confirmation.RecoveryCodes[0]).And.NotBe("[]");
                return 0;
            });

            var challengeLogin = await TestApi.SendAsync(fixture, HttpMethod.Post, "/api/v1/auth/login", body: new LoginRequest(user.Email, TestApi.Password));
            challengeLogin.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            TestApi.GetSetCookieHeader(challengeLogin).Should().BeNull();
            var challengeProblem = await TestApi.ReadProblemAsync(challengeLogin);
            TestApi.ShouldBeProblem(challengeProblem, ErrorCodes.MfaRequired, 401);
            var challengeToken = challengeProblem.GetProperty("challengeToken").GetString()!;
            challengeToken.Should().NotBeNullOrWhiteSpace();
            challengeProblem.GetProperty("expiresInSeconds").GetInt32().Should().Be(300);

            var wrongVerify = await TestApi.SendAsync(
                fixture,
                HttpMethod.Post,
                "/api/v1/auth/mfa/verify",
                body: new MfaVerifyRequest(challengeToken, "000000"));
            wrongVerify.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            var wrongProblem = await TestApi.ReadProblemAsync(wrongVerify);
            TestApi.ShouldBeProblem(wrongProblem, ErrorCodes.MfaInvalid, 401);
            wrongProblem.GetProperty("attemptsRemaining").GetInt32().Should().Be(4);

            var verifyResponse = await TestApi.SendAsync(
                fixture,
                HttpMethod.Post,
                "/api/v1/auth/mfa/verify",
                body: new MfaVerifyRequest(challengeToken, TestApi.Totp(enrollment.Secret)));
            verifyResponse.StatusCode.Should().Be(HttpStatusCode.OK);
            var verified = (await verifyResponse.Content.ReadFromJsonAsync<TokenResponse>())!;
            verified.MfaEnrollmentRequired.Should().BeFalse();
            TestApi.GetSetCookieHeader(verifyResponse).Should().Contain("httponly");
            TestApi.DecodeJwtPayload(verified.AccessToken).GetProperty("perm").EnumerateArray()
                .Select(e => e.GetString()).Should().Contain("iam.role.manage");

            var replay = await TestApi.SendAsync(
                fixture,
                HttpMethod.Post,
                "/api/v1/auth/mfa/verify",
                body: new MfaVerifyRequest(challengeToken, TestApi.Totp(enrollment.Secret)));
            replay.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            TestApi.ShouldBeProblem(await TestApi.ReadProblemAsync(replay), ErrorCodes.MfaInvalid, 401);

            var secondLogin = await TestApi.SendAsync(fixture, HttpMethod.Post, "/api/v1/auth/login", body: new LoginRequest(user.Email, TestApi.Password));
            var secondChallenge = (await TestApi.ReadProblemAsync(secondLogin)).GetProperty("challengeToken").GetString()!;
            var recoveryCode = confirmation.RecoveryCodes[0];
            var recoveryVerify = await TestApi.SendAsync(
                fixture,
                HttpMethod.Post,
                "/api/v1/auth/mfa/verify",
                body: new MfaVerifyRequest(secondChallenge, recoveryCode.ToLowerInvariant()));
            recoveryVerify.StatusCode.Should().Be(HttpStatusCode.OK);

            var thirdLogin = await TestApi.SendAsync(fixture, HttpMethod.Post, "/api/v1/auth/login", body: new LoginRequest(user.Email, TestApi.Password));
            var thirdChallenge = (await TestApi.ReadProblemAsync(thirdLogin)).GetProperty("challengeToken").GetString()!;
            var reusedRecovery = await TestApi.SendAsync(
                fixture,
                HttpMethod.Post,
                "/api/v1/auth/mfa/verify",
                body: new MfaVerifyRequest(thirdChallenge, recoveryCode));
            reusedRecovery.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            TestApi.ShouldBeProblem(await TestApi.ReadProblemAsync(reusedRecovery), ErrorCodes.MfaInvalid, 401);
            var totpFinish = await TestApi.SendAsync(
                fixture,
                HttpMethod.Post,
                "/api/v1/auth/mfa/verify",
                body: new MfaVerifyRequest(thirdChallenge, TestApi.Totp(enrollment.Secret)));
            totpFinish.StatusCode.Should().Be(HttpStatusCode.OK);
            var freshToken = (await totpFinish.Content.ReadFromJsonAsync<TokenResponse>())!.AccessToken;

            var badStepUp = await TestApi.SendAsync(
                fixture,
                HttpMethod.Post,
                "/api/v1/auth/mfa/step-up",
                freshToken,
                new MfaStepUpRequest("000000"));
            badStepUp.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            TestApi.ShouldBeProblem(await TestApi.ReadProblemAsync(badStepUp), ErrorCodes.MfaInvalid, 400);

            var stepUpResponse = await TestApi.SendAsync(
                fixture,
                HttpMethod.Post,
                "/api/v1/auth/mfa/step-up",
                freshToken,
                new MfaStepUpRequest(TestApi.Totp(enrollment.Secret)));
            stepUpResponse.StatusCode.Should().Be(HttpStatusCode.OK);
            var stepUp = (await stepUpResponse.Content.ReadFromJsonAsync<MfaStepUpResponse>())!;
            stepUp.MfaToken.Should().NotBeNullOrWhiteSpace();
            stepUp.ExpiresInSeconds.Should().Be(300);

            var fourthLogin = await TestApi.SendAsync(fixture, HttpMethod.Post, "/api/v1/auth/login", body: new LoginRequest(user.Email, TestApi.Password));
            var fourthChallenge = (await TestApi.ReadProblemAsync(fourthLogin)).GetProperty("challengeToken").GetString()!;
            for (var attempt = 0; attempt < MfaChallengeStore.MaxChallengeAttempts; attempt++)
            {
                var invalid = await TestApi.SendAsync(
                    fixture,
                    HttpMethod.Post,
                    "/api/v1/auth/mfa/verify",
                    body: new MfaVerifyRequest(fourthChallenge, "000000"));
                invalid.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            }

            var locked = await TestApi.SendAsync(
                fixture,
                HttpMethod.Post,
                "/api/v1/auth/mfa/verify",
                body: new MfaVerifyRequest(fourthChallenge, TestApi.Totp(enrollment.Secret)));
            locked.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
            TestApi.ShouldBeProblem(await TestApi.ReadProblemAsync(locked), ErrorCodes.RateLimited, 429);
        }
        finally
        {
            await TestApi.CleanupUserAsync(fixture, user);
        }
    }

    [Fact]
    public async Task Non_privileged_user_skips_mfa_and_cannot_step_up_before_enrolling()
    {
        var user = await TestApi.CreateUserAsync(fixture, ["workflow.task.read", "audit.read"]);
        try
        {
            var login = await TestApi.LoginAsync(fixture, user.Email);
            login.MfaEnrollmentRequired.Should().BeFalse();
            TestApi.DecodeJwtPayload(login.AccessToken).GetProperty("perm").EnumerateArray()
                .Select(e => e.GetString()).Should().BeEquivalentTo(["workflow.task.read", "audit.read"]);

            var stepUp = await TestApi.SendAsync(
                fixture,
                HttpMethod.Post,
                "/api/v1/auth/mfa/step-up",
                login.AccessToken,
                new MfaStepUpRequest("123456"));
            stepUp.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            var problem = await TestApi.ReadProblemAsync(stepUp);
            TestApi.ShouldBeProblem(problem, ErrorCodes.MfaRequired, 403);
            problem.GetProperty("enrollmentRequired").GetBoolean().Should().BeTrue();

            var roles = await TestApi.SendAsync(fixture, HttpMethod.Get, "/api/v1/roles", login.AccessToken);
            roles.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            TestApi.ShouldBeProblem(await TestApi.ReadProblemAsync(roles), ErrorCodes.Forbidden, 403);
        }
        finally
        {
            await TestApi.CleanupUserAsync(fixture, user);
        }
    }
}
