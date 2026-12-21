using System.Text.RegularExpressions;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Santechture.Shared.Numbering;
using Xunit;

namespace Santechture.Tests.Integration;

[Collection("api")]
public sealed class DocumentNumberTests(ApiFixture fixture)
{
    [Fact]
    public async Task Document_numbers_are_unique_and_gap_free_under_concurrency()
    {
        await fixture.WithDbAsync(async (_, _) => 0);
        var scopeFactory = fixture.Services.GetRequiredService<IServiceScopeFactory>();
        var docType = "T" + Guid.NewGuid().ToString("N")[..5].ToUpperInvariant();
        var year = DateTimeOffset.UtcNow.Year;
        const int count = 12;

        var numbers = await Task.WhenAll(Enumerable.Range(0, count).Select(_ => Task.Run(async () =>
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            return await scope.ServiceProvider.GetRequiredService<DocumentNumberService>().NextAsync(docType);
        })));

        numbers.Should().OnlyHaveUniqueItems();
        numbers.Should().OnlyContain(number => Regex.IsMatch(number, $"^{docType}-{year}-\\d{{6}}$"));
        var sequences = numbers
            .Select(number => int.Parse(number[(number.LastIndexOf('-') + 1)..], System.Globalization.CultureInfo.InvariantCulture))
            .Order()
            .ToList();
        sequences.Should().Equal(Enumerable.Range(1, count));
    }
}
