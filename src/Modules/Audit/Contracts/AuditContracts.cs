using System.Text.Json;

namespace Santechture.Modules.Audit.Contracts;

public sealed record AuditEventResponse(
    long Id,
    DateTimeOffset OccurredAt,
    Guid? ActorUserId,
    string? ActorRole,
    string Action,
    string EntityType,
    string EntityId,
    Guid CorrelationId,
    string? Ip,
    string? UserAgent,
    JsonElement? Before,
    JsonElement? After,
    string PrevHash,
    string EventHash);

public sealed record AuditEventPage(IReadOnlyList<AuditEventResponse> Items, int Total, int Page, int PageSize);

public sealed record AuditVerifyResponse(
    bool Verified,
    int EventCount,
    long LastEventId,
    string HeadHash,
    long? FirstBrokenEventId,
    string? Reason,
    DateTimeOffset CheckedAt);

public sealed record AuditDailyCount(DateOnly Date, int Count);

public sealed record AuditModuleCount(string Module, int Count);

public sealed record AuditStatsResponse(
    int TotalEvents,
    int WindowDays,
    int WindowTotal,
    IReadOnlyList<AuditDailyCount> Daily,
    IReadOnlyList<AuditModuleCount> ByModule,
    DateTimeOffset GeneratedAt);
