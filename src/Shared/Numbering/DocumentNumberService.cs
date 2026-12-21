using System.Data;
using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Santechture.Shared.Persistence;

namespace Santechture.Shared.Numbering;

/// <summary>Gap-free document numbers per document type and year (row lock through INSERT ... ON CONFLICT).</summary>
public sealed class DocumentNumberService(SantechtureDbContext db)
{
    public async Task<string> NextAsync(string docType, CancellationToken cancellationToken = default)
    {
        var year = DateTimeOffset.UtcNow.Year;
        DbConnection connection = db.Database.GetDbConnection();
        if (connection.State != ConnectionState.Open)
        {
            await connection.OpenAsync(cancellationToken);
        }

        await using DbCommand command = connection.CreateCommand();
        command.Transaction = db.Database.CurrentTransaction?.GetDbTransaction();
        command.CommandText = """
            INSERT INTO core.document_sequence (doc_type, year, last_number, created_at, updated_at)
            VALUES (@docType, @year, 1, now(), now())
            ON CONFLICT (doc_type, year)
            DO UPDATE SET last_number = core.document_sequence.last_number + 1, updated_at = now()
            RETURNING last_number;
            """;

        var docTypeParameter = command.CreateParameter();
        docTypeParameter.ParameterName = "docType";
        docTypeParameter.Value = docType;
        command.Parameters.Add(docTypeParameter);

        var yearParameter = command.CreateParameter();
        yearParameter.ParameterName = "year";
        yearParameter.Value = year;
        command.Parameters.Add(yearParameter);

        var number = Convert.ToInt64(await command.ExecuteScalarAsync(cancellationToken));
        return $"{docType}-{year}-{number:D6}";
    }
}
