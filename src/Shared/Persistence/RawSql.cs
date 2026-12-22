using System.Data;
using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Santechture.Shared.Persistence;

/// <summary>Shared ADO.NET plumbing for raw queries that must run on the DbContext connection and transaction.</summary>
public static class RawSql
{
    public static async Task<DbConnection> OpenAsync(SantechtureDbContext db, CancellationToken cancellationToken)
    {
        DbConnection connection = db.Database.GetDbConnection();
        if (connection.State != ConnectionState.Open)
        {
            await connection.OpenAsync(cancellationToken);
        }

        return connection;
    }

    public static DbCommand CreateCommand(
        SantechtureDbContext db,
        DbConnection connection,
        string sql,
        IEnumerable<(string Name, object Value)> parameters)
    {
        DbCommand command = connection.CreateCommand();
        command.CommandText = sql;
        command.Transaction = db.Database.CurrentTransaction?.GetDbTransaction();
        foreach (var (name, value) in parameters)
        {
            AddParameter(command, name, value);
        }

        return command;
    }

    public static async Task<T> ScalarAsync<T>(
        SantechtureDbContext db,
        string sql,
        IEnumerable<(string Name, object Value)> parameters,
        CancellationToken cancellationToken)
    {
        DbConnection connection = await OpenAsync(db, cancellationToken);
        await using DbCommand command = CreateCommand(db, connection, sql, parameters);
        var value = await command.ExecuteScalarAsync(cancellationToken);
        return (T)Convert.ChangeType(value!, typeof(T));
    }

    public static void AddParameter(DbCommand command, string name, object value)
    {
        DbParameter parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }
}
