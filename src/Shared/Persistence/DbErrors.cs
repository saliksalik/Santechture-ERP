using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Santechture.Shared.Persistence;

public static class DbErrors
{
    public static bool IsUniqueViolation(DbUpdateException exception, string? constraintName = null)
    {
        var postgres = exception.InnerException as PostgresException
            ?? exception.InnerException?.InnerException as PostgresException;
        return postgres is not null
            && postgres.SqlState == PostgresErrorCodes.UniqueViolation
            && (constraintName is null || string.Equals(postgres.ConstraintName, constraintName, StringComparison.OrdinalIgnoreCase));
    }
}
