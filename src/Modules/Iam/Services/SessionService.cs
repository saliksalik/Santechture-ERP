using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Santechture.Modules.Iam.Contracts;
using Santechture.Modules.Iam.Entities;
using Santechture.Modules.Iam.Security;
using Santechture.Shared.Persistence;
using Santechture.Shared.Text;
using StackExchange.Redis;

namespace Santechture.Modules.Iam.Services;

public sealed class SessionService(
    SantechtureDbContext db,
    IConnectionMultiplexer redis,
    IOptions<IamSessionOptions> options)
{
    internal static string RevokedKey(Guid sessionId) => $"iam:revoked:sid:{sessionId}";

    public async Task<Session> CreateAsync(Guid userId, string? ipAddress, string? userAgent, CancellationToken cancellationToken = default)
    {
        // Serialise session creation per user: without the lock, two parallel logins could both observe the same
        // active-session count and exceed the MaxConcurrent policy.
        var ownsTransaction = db.Database.CurrentTransaction is null;
        await using var ownedTransaction = ownsTransaction
            ? await db.Database.BeginTransactionAsync(cancellationToken)
            : null;
        await DbLocks.AcquireAsync(db, DbLocks.SessionKey(userId), cancellationToken);

        var now = DateTimeOffset.UtcNow;
        var active = await db.Set<Session>()
            .Where(s => s.UserId == userId && s.RevokedAt == null && s.ExpiresAt > now)
            .OrderBy(s => s.CreatedAt)
            .ToListAsync(cancellationToken);

        var overflow = Math.Max(0, active.Count - (options.Value.MaxConcurrent - 1));
        var revoked = active.Take(overflow).ToList();
        foreach (var session in revoked)
        {
            MarkRevoked(session, "concurrent_session_limit", now);
        }

        var created = new Session
        {
            UserId = userId,
            IpAddress = ipAddress,
            UserAgent = userAgent.Truncate(512),
            CreatedAt = now,
            LastActiveAt = now,
            ExpiresAt = now.AddHours(options.Value.AbsoluteHours)
        };
        db.Set<Session>().Add(created);
        await db.SaveChangesAsync(cancellationToken);
        if (ownedTransaction is not null)
        {
            await ownedTransaction.CommitAsync(cancellationToken);
        }

        foreach (var session in revoked)
        {
            await MarkRevokedInRedisAsync(session, now);
        }

        return created;
    }

    public async Task RevokeAsync(Session session, string reason, CancellationToken cancellationToken = default)
    {
        if (session.RevokedAt is not null)
        {
            return;
        }

        var now = DateTimeOffset.UtcNow;
        MarkRevoked(session, reason, now);
        await db.SaveChangesAsync(cancellationToken);
        await MarkRevokedInRedisAsync(session, now);
    }

    public async Task<bool> RevokeByIdAsync(Guid sessionId, string reason, CancellationToken cancellationToken = default)
    {
        var session = await db.Set<Session>().SingleOrDefaultAsync(s => s.Id == sessionId, cancellationToken);
        if (session is null)
        {
            return false;
        }

        await RevokeAsync(session, reason, cancellationToken);
        return true;
    }

    public Task<int> RevokeAllForUserAsync(Guid userId, string reason, CancellationToken cancellationToken = default) =>
        RevokeSessionsAsync(userId, keepSessionId: null, reason, cancellationToken);

    public Task<int> RevokeOthersAsync(Guid userId, Guid? keepSessionId, string reason, CancellationToken cancellationToken = default) =>
        RevokeSessionsAsync(userId, keepSessionId, reason, cancellationToken);

    private async Task<int> RevokeSessionsAsync(Guid userId, Guid? keepSessionId, string reason, CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var active = await db.Set<Session>()
            .Where(s => s.UserId == userId && s.RevokedAt == null && s.ExpiresAt > now
                && (keepSessionId == null || s.Id != keepSessionId))
            .ToListAsync(cancellationToken);
        if (active.Count == 0)
        {
            return 0;
        }

        foreach (var session in active)
        {
            MarkRevoked(session, reason, now);
        }

        await db.SaveChangesAsync(cancellationToken);
        foreach (var session in active)
        {
            await MarkRevokedInRedisAsync(session, now);
        }

        return active.Count;
    }

    public Task<List<SessionResponse>> ListActiveAsync(Guid? currentSessionId, CancellationToken cancellationToken = default)
    {
        var now = DateTimeOffset.UtcNow;
        return (
            from session in db.Set<Session>()
            join user in db.Set<User>() on session.UserId equals user.Id
            where session.RevokedAt == null && session.ExpiresAt > now
            orderby session.CreatedAt descending
            select new SessionResponse(
                session.Id,
                user.Email,
                user.FullName,
                session.IpAddress,
                session.UserAgent,
                session.CreatedAt,
                session.LastActiveAt,
                session.ExpiresAt,
                session.Id == currentSessionId)
        ).ToListAsync(cancellationToken);
    }

    private async Task MarkRevokedInRedisAsync(Session session, DateTimeOffset now)
    {
        var ttl = session.ExpiresAt - now;
        if (ttl > TimeSpan.Zero)
        {
            await redis.GetDatabase().StringSetAsync(RevokedKey(session.Id), "1", ttl);
        }
    }

    private static void MarkRevoked(Session session, string reason, DateTimeOffset now)
    {
        session.RevokedAt = now;
        session.RevokeReason = reason;
    }
}
