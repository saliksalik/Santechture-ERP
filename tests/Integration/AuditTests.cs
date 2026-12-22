using System.Data;
using System.Net;
using System.Net.Http.Json;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Santechture.Modules.Audit;
using Santechture.Modules.Audit.Contracts;
using Santechture.Modules.Iam.Contracts;
using Santechture.Modules.Iam.Entities;
using Santechture.Shared.Errors;
using Santechture.Shared.Persistence;
using Xunit;

namespace Santechture.Tests.Integration;

[Collection("api")]
public sealed class AuditTests(ApiFixture fixture)
{
    [Fact]
    public async Task Audit_events_capture_actor_are_filterable_and_verify_is_green_with_checkpoint()
    {
        await fixture.EnsureSeededAsync();
        var admin = await TestApi.CreateElevatedAdminAsync(fixture);
        RoleResponse? role = null;
        TestUser? reader = null;
        try
        {
            role = await CreateRoleAsync(admin);

            var eventsResponse = await TestApi.SendAsync(
                fixture,
                HttpMethod.Get,
                "/api/v1/audit/events?action=role.created&entityType=role&page=1&pageSize=200",
                admin.AccessToken);
            eventsResponse.StatusCode.Should().Be(HttpStatusCode.OK);
            var page = (await eventsResponse.Content.ReadFromJsonAsync<AuditEventPage>())!;
            page.Total.Should().BeGreaterThanOrEqualTo(1);
            var created = page.Items.FirstOrDefault(e => e.EntityId == role.Id.ToString());
            created.Should().NotBeNull();
            created!.Action.Should().Be("role.created");
            created.EntityType.Should().Be("role");
            created.ActorUserId.Should().Be(admin.User.Id);
            created.ActorRole.Should().Be("Administrator");
            created.CorrelationId.Should().NotBeEmpty();
            created.Before.Should().BeNull();
            created.After.Should().NotBeNull();
            created.After!.Value.GetProperty("name").GetString().Should().Be(role.Name);
            created.PrevHash.Should().MatchRegex("^[0-9a-f]{64}$");
            created.EventHash.Should().MatchRegex("^[0-9a-f]{64}$");

            var pagedResponse = await TestApi.SendAsync(fixture, HttpMethod.Get, "/api/v1/audit/events?entityType=role&page=1&pageSize=2", admin.AccessToken);
            var paged = (await pagedResponse.Content.ReadFromJsonAsync<AuditEventPage>())!;
            paged.Page.Should().Be(1);
            paged.PageSize.Should().Be(2);
            paged.Items.Count.Should().BeLessThanOrEqualTo(2);

            var verifyResponse = await TestApi.SendAsync(fixture, HttpMethod.Post, "/api/v1/audit/verify", admin.AccessToken);
            verifyResponse.StatusCode.Should().Be(HttpStatusCode.OK);
            var verify = (await verifyResponse.Content.ReadFromJsonAsync<AuditVerifyResponse>())!;
            verify.Verified.Should().BeTrue();
            verify.EventCount.Should().BeGreaterThanOrEqualTo(1);
            verify.FirstBrokenEventId.Should().BeNull();
            verify.HeadHash.Should().MatchRegex("^[0-9a-f]{64}$");
            verify.CheckedAt.Should().BeCloseTo(DateTimeOffset.UtcNow, TimeSpan.FromMinutes(1));

            var nightly = await fixture.WithDbAsync(async (_, services) =>
                await services.GetRequiredService<AuditMaintenanceService>().RunNightlyAsync());
            nightly.Verified.Should().BeTrue();
            var checkpoints = await CountCheckpointsAsync(nightly.LastEventId, nightly.HeadHash);
            checkpoints.Should().Be(1);

            var anonymous = await fixture.Client.GetAsync("/api/v1/audit/events");
            anonymous.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

            reader = await TestApi.CreateUserAsync(fixture, ["workflow.task.read"]);
            var readerToken = (await TestApi.LoginAsync(fixture, reader.Email)).AccessToken;
            var forbidden = await TestApi.SendAsync(fixture, HttpMethod.Get, "/api/v1/audit/events", readerToken);
            forbidden.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            TestApi.ShouldBeProblem(await TestApi.ReadProblemAsync(forbidden), ErrorCodes.Forbidden, 403);
        }
        finally
        {
            if (role is not null)
            {
                await DeleteRoleAsync(role.Id);
            }

            if (reader is not null)
            {
                await TestApi.CleanupUserAsync(fixture, reader);
            }

            await TestApi.CleanupUserAsync(fixture, admin.User);
        }
    }

    [Fact]
    public async Task Audit_chain_is_append_only_and_tampering_is_detected_then_restored()
    {
        await fixture.EnsureSeededAsync();
        var admin = await TestApi.CreateElevatedAdminAsync(fixture);
        RoleResponse? role = null;
        try
        {
            role = await CreateRoleAsync(admin);
            var target = await FindLatestRoleEventAsync(role.Id);

            var (updateException, deleteException, truncateException) = await fixture.WithDbAsync(async (db, _) =>
            {
                Exception? update = null;
                Exception? delete = null;
                Exception? truncate = null;
                try
                {
                    await db.Database.ExecuteSqlRawAsync(
                        "UPDATE audit.audit_events SET after_state = jsonb_build_object('tampered', true) WHERE id = {0}",
                        target.Id);
                }
                catch (Exception exception)
                {
                    update = exception;
                }

                try
                {
                    await db.Database.ExecuteSqlRawAsync("DELETE FROM audit.audit_events WHERE id = {0}", target.Id);
                }
                catch (Exception exception)
                {
                    delete = exception;
                }

                try
                {
                    await db.Database.ExecuteSqlRawAsync("TRUNCATE audit.audit_events");
                }
                catch (Exception exception)
                {
                    truncate = exception;
                }

                return (update, delete, truncate);
            });
            updateException.Should().BeOfType<PostgresException>().Which.SqlState.Should().Be("42501");
            deleteException.Should().BeOfType<PostgresException>().Which.SqlState.Should().Be("42501");
            truncateException.Should().BeOfType<PostgresException>().Which.SqlState.Should().Be("42501");

            await WithTriggersDisabledAsync(async db =>
                await db.Database.ExecuteSqlRawAsync(
                    "UPDATE audit.audit_events SET after_state = jsonb_set(after_state, ARRAY['tampered'], 'true'::jsonb) WHERE id = {0}",
                    target.Id));
            var tampered = await VerifyAsync(admin.AccessToken);
            tampered.Verified.Should().BeFalse();
            tampered.FirstBrokenEventId.Should().Be(target.Id);
            tampered.Reason.Should().Be("hash mismatch");

            await WithTriggersDisabledAsync(async db =>
                await db.Database.ExecuteSqlRawAsync(
                    "UPDATE audit.audit_events SET after_state = {0}::jsonb WHERE id = {1}",
                    target.AfterJson,
                    target.Id));
            (await VerifyAsync(admin.AccessToken)).Verified.Should().BeTrue();

            await WithTriggersDisabledAsync(async db =>
                await db.Database.ExecuteSqlRawAsync(
                    "UPDATE audit.audit_events SET prev_hash = decode(repeat('ab', 32), 'hex') WHERE id = {0}",
                    target.Id));
            var brokenLink = await VerifyAsync(admin.AccessToken);
            brokenLink.Verified.Should().BeFalse();
            brokenLink.FirstBrokenEventId.Should().Be(target.Id);
            brokenLink.Reason.Should().Be("chain link broken");

            await WithTriggersDisabledAsync(async db =>
                await db.Database.ExecuteSqlRawAsync(
                    "UPDATE audit.audit_events SET prev_hash = decode({0}, 'hex') WHERE id = {1}",
                    target.PrevHashHex,
                    target.Id));
            (await VerifyAsync(admin.AccessToken)).Verified.Should().BeTrue();
        }
        finally
        {
            if (role is not null)
            {
                await DeleteRoleAsync(role.Id);
            }

            await TestApi.CleanupUserAsync(fixture, admin.User);
        }
    }

    [Fact]
    public async Task Audit_never_records_password_hashes_and_respects_read_and_verify_permissions()
    {
        await fixture.EnsureSeededAsync();
        var admin = await TestApi.CreateElevatedAdminAsync(fixture);
        Guid? createdUserId = null;
        TestUser? plainReader = null;
        TestUser? auditor = null;
        try
        {
            var created = await TestApi.SendAsync(
                fixture,
                HttpMethod.Post,
                "/api/v1/users",
                admin.AccessToken,
                new CreateUserRequest($"secret-{Guid.NewGuid():N}@santechture.local", "Secret Test User", TestApi.Password, []));
            created.StatusCode.Should().Be(HttpStatusCode.OK);
            var user = (await created.Content.ReadFromJsonAsync<UserResponse>())!;
            createdUserId = user.Id;

            var eventsResponse = await TestApi.SendAsync(
                fixture,
                HttpMethod.Get,
                "/api/v1/audit/events?action=user.created&entityType=user&page=1&pageSize=200",
                admin.AccessToken);
            var events = (await eventsResponse.Content.ReadFromJsonAsync<AuditEventPage>())!;
            var userEvent = events.Items.FirstOrDefault(e => e.EntityId == user.Id.ToString());
            userEvent.Should().NotBeNull();
            userEvent!.After.Should().NotBeNull();
            userEvent.After!.Value.TryGetProperty("passwordHash", out _).Should().BeFalse();
            userEvent.After.Value.TryGetProperty("email", out var emailProperty).Should().BeTrue();
            emailProperty.GetString().Should().Be(user.Email);

            plainReader = await TestApi.CreateUserAsync(fixture, ["workflow.task.read"]);
            var plainToken = (await TestApi.LoginAsync(fixture, plainReader.Email)).AccessToken;
            (await TestApi.SendAsync(fixture, HttpMethod.Get, "/api/v1/audit/events", plainToken)).StatusCode.Should().Be(HttpStatusCode.Forbidden);

            auditor = await TestApi.CreateUserAsync(fixture, ["audit.read"]);
            var auditorToken = (await TestApi.LoginAsync(fixture, auditor.Email)).AccessToken;
            (await TestApi.SendAsync(fixture, HttpMethod.Get, "/api/v1/audit/events?pageSize=5", auditorToken)).StatusCode.Should().Be(HttpStatusCode.OK);
            var verifyForbidden = await TestApi.SendAsync(fixture, HttpMethod.Post, "/api/v1/audit/verify", auditorToken);
            verifyForbidden.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            TestApi.ShouldBeProblem(await TestApi.ReadProblemAsync(verifyForbidden), ErrorCodes.Forbidden, 403);
        }
        finally
        {
            if (createdUserId is { } userId)
            {
                await DeleteUserAsync(userId);
            }

            if (plainReader is not null)
            {
                await TestApi.CleanupUserAsync(fixture, plainReader);
            }

            if (auditor is not null)
            {
                await TestApi.CleanupUserAsync(fixture, auditor);
            }

            await TestApi.CleanupUserAsync(fixture, admin.User);
        }
    }

    [Fact]
    public async Task Audit_stats_summarise_total_window_and_modules_and_require_read_permission()
    {
        await fixture.EnsureSeededAsync();
        var admin = await TestApi.CreateElevatedAdminAsync(fixture);
        TestUser? plainReader = null;
        try
        {
            var response = await TestApi.SendAsync(fixture, HttpMethod.Get, "/api/v1/audit/stats", admin.AccessToken);
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            var stats = (await response.Content.ReadFromJsonAsync<AuditStatsResponse>())!;
            stats.WindowDays.Should().Be(14);
            stats.TotalEvents.Should().BeGreaterThanOrEqualTo(stats.WindowTotal);
            stats.WindowTotal.Should().BeGreaterThanOrEqualTo(1);
            stats.Daily.Should().HaveCount(14);
            stats.Daily.Select(day => day.Date).Should().Equal(stats.Daily.Select(day => day.Date).OrderBy(date => date));
            stats.Daily[^1].Date.Should().Be(DateOnly.FromDateTime(DateTime.UtcNow));
            stats.Daily.Sum(day => day.Count).Should().Be(stats.WindowTotal);
            stats.ByModule.Sum(item => item.Count).Should().Be(stats.WindowTotal);
            stats.ByModule.Should().Contain(item => item.Module == "auth" && item.Count >= 1);
            stats.GeneratedAt.Should().BeCloseTo(DateTimeOffset.UtcNow, TimeSpan.FromMinutes(1));

            var sevenDaysResponse = await TestApi.SendAsync(fixture, HttpMethod.Get, "/api/v1/audit/stats?days=7", admin.AccessToken);
            sevenDaysResponse.StatusCode.Should().Be(HttpStatusCode.OK);
            var sevenDays = (await sevenDaysResponse.Content.ReadFromJsonAsync<AuditStatsResponse>())!;
            sevenDays.WindowDays.Should().Be(7);
            sevenDays.Daily.Should().HaveCount(7);
            sevenDays.Daily.Sum(day => day.Count).Should().Be(sevenDays.WindowTotal);

            (await fixture.Client.GetAsync("/api/v1/audit/stats")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            plainReader = await TestApi.CreateUserAsync(fixture, ["workflow.task.read"]);
            var plainToken = (await TestApi.LoginAsync(fixture, plainReader.Email)).AccessToken;
            (await TestApi.SendAsync(fixture, HttpMethod.Get, "/api/v1/audit/stats", plainToken)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }
        finally
        {
            if (plainReader is not null)
            {
                await TestApi.CleanupUserAsync(fixture, plainReader);
            }

            await TestApi.CleanupUserAsync(fixture, admin.User);
        }
    }

    private async Task<RoleResponse> CreateRoleAsync(ElevatedSession admin)
    {
        var name = $"Audit Role {Guid.NewGuid():N}";
        var response = await TestApi.SendAsync(
            fixture,
            HttpMethod.Post,
            "/api/v1/roles",
            admin.AccessToken,
            new CreateRoleRequest(name, "audit test", ["audit.read"]),
            admin.StepUpToken);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<RoleResponse>())!;
    }

    private async Task<AuditVerifyResponse> VerifyAsync(string accessToken)
    {
        var response = await TestApi.SendAsync(fixture, HttpMethod.Post, "/api/v1/audit/verify", accessToken);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<AuditVerifyResponse>())!;
    }

    private Task WithTriggersDisabledAsync(Func<SantechtureDbContext, Task> action) =>
        fixture.WithDbAsync(async (db, _) =>
        {
            await db.Database.ExecuteSqlRawAsync("ALTER TABLE audit.audit_events DISABLE TRIGGER USER");
            try
            {
                await action(db);
            }
            finally
            {
                await db.Database.ExecuteSqlRawAsync("ALTER TABLE audit.audit_events ENABLE TRIGGER USER");
            }

            return 0;
        });

    private async Task<(long Id, string AfterJson, string PrevHashHex)> FindLatestRoleEventAsync(Guid roleId)
    {
        return await fixture.WithDbAsync(async (db, _) =>
        {
            var connection = await OpenConnectionAsync(db);
            await using var command = connection.CreateCommand();
            command.CommandText = """
                SELECT id, after_state::text, encode(prev_hash, 'hex')
                FROM audit.audit_events
                WHERE action = 'role.created' AND entity_id = @entityId
                ORDER BY id DESC
                LIMIT 1;
                """;
            var parameter = command.CreateParameter();
            parameter.ParameterName = "entityId";
            parameter.Value = roleId.ToString();
            command.Parameters.Add(parameter);
            await using var reader = await command.ExecuteReaderAsync();
            (await reader.ReadAsync()).Should().BeTrue();
            return (reader.GetInt64(0), reader.GetString(1), reader.GetString(2));
        });
    }

    private Task<long> CountCheckpointsAsync(long uptoEventId, string chainHashHex) =>
        fixture.WithDbAsync(async (db, _) =>
        {
            var connection = await OpenConnectionAsync(db);
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT count(*) FROM audit.audit_checkpoints WHERE upto_event_id = @upto AND chain_hash = decode(@hash, 'hex');";
            var upto = command.CreateParameter();
            upto.ParameterName = "upto";
            upto.Value = uptoEventId;
            command.Parameters.Add(upto);
            var hash = command.CreateParameter();
            hash.ParameterName = "hash";
            hash.Value = chainHashHex;
            command.Parameters.Add(hash);
            return Convert.ToInt64(await command.ExecuteScalarAsync());
        });

    private static async Task<System.Data.Common.DbConnection> OpenConnectionAsync(SantechtureDbContext db)
    {
        var connection = db.Database.GetDbConnection();
        if (connection.State != ConnectionState.Open)
        {
            await connection.OpenAsync();
        }

        return connection;
    }

    private Task DeleteRoleAsync(Guid roleId) =>
        fixture.WithDbAsync(async (db, _) =>
        {
            var role = await db.Set<Role>().SingleOrDefaultAsync(r => r.Id == roleId);
            if (role is not null)
            {
                db.Set<Role>().Remove(role);
                await db.SaveChangesAsync();
            }

            return 0;
        });

    private Task DeleteUserAsync(Guid userId) =>
        fixture.WithDbAsync(async (db, _) =>
        {
            var user = await db.Set<User>().SingleOrDefaultAsync(u => u.Id == userId);
            if (user is not null)
            {
                db.Set<User>().Remove(user);
                await db.SaveChangesAsync();
            }

            return 0;
        });
}
