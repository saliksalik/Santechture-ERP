namespace Santechture.Modules.Iam.Contracts;

public sealed record MfaEnrollResponse(string Secret, string ProvisioningUri);

public sealed record MfaConfirmRequest(string Code);

public sealed record MfaConfirmResponse(IReadOnlyList<string> RecoveryCodes);

public sealed record MfaVerifyRequest(string ChallengeToken, string Code);

public sealed record MfaStepUpRequest(string Code);

public sealed record MfaStepUpResponse(string MfaToken, int ExpiresInSeconds);
