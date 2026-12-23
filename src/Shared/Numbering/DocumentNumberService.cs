using Santechture.Shared.Persistence;

namespace Santechture.Shared.Numbering;

/// <summary>Gap-free document numbers per document type and year (row lock through INSERT ... ON CONFLICT).</summary>
public sealed class DocumentNumberService(SantechtureDbContext db)
{
    public async Task<string> NextAsync(string docType, CancellationToken cancellationToken = default)
    {
        var year = DateTimeOffset.UtcNow.Year;
        var number = await RawSql.ScalarAsync<long>(
            db,
            """
            INSERT INTO core.document_sequence (doc_type, year, last_number, created_at, updated_at)
            VALUES (@docType, @year, 1, now(), now())
            ON CONFLICT (doc_type, year)
            DO UPDATE SET last_number = core.document_sequence.last_number + 1, updated_at = now()
            RETURNING last_number;
            """,
            [("docType", docType), ("year", year)],
            cancellationToken);
        return $"{docType}-{year}-{number:D6}";
    }

    /// <summary>Reserves a contiguous range of document numbers in a single round-trip.</summary>
    public async Task<IReadOnlyList<string>> NextManyAsync(string docType, int count, CancellationToken cancellationToken = default)
    {
        if (count <= 0)
        {
            return [];
        }

        var year = DateTimeOffset.UtcNow.Year;
        var last = await RawSql.ScalarAsync<long>(
            db,
            """
            INSERT INTO core.document_sequence (doc_type, year, last_number, created_at, updated_at)
            VALUES (@docType, @year, @count, now(), now())
            ON CONFLICT (doc_type, year)
            DO UPDATE SET last_number = core.document_sequence.last_number + @count, updated_at = now()
            RETURNING last_number;
            """,
            [("docType", docType), ("year", year), ("count", (long)count)],
            cancellationToken);
        var first = last - count + 1;
        return Enumerable.Range(0, count).Select(offset => $"{docType}-{year}-{first + offset:D6}").ToList();
    }
}
