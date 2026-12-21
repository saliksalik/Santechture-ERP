using System.Net;
using AwesomeAssertions;
using Xunit;

namespace Santechture.Tests.Integration;

[Collection("api")]
public sealed class HealthTests(ApiFixture fixture)
{
    [Fact]
    public async Task Live_returns_healthy()
    {
        var response = await fixture.Client.GetAsync("/health/live");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync()).Should().Be("Healthy");
    }

    [Fact]
    public async Task Ready_returns_healthy_against_postgres_and_redis()
    {
        var response = await fixture.Client.GetAsync("/health/ready");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync()).Should().Be("Healthy");
    }

    [Fact]
    public async Task Correlation_id_is_echoed_and_generated_when_missing()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/health/live");
        request.Headers.Add("X-Correlation-Id", "test-correlation-123");

        var echoed = await fixture.Client.SendAsync(request);
        echoed.Headers.GetValues("X-Correlation-Id").Should().ContainSingle().Which.Should().Be("test-correlation-123");

        var generated = await fixture.Client.GetAsync("/health/live");
        generated.Headers.GetValues("X-Correlation-Id").Should().ContainSingle();
    }

    [Fact]
    public async Task Openapi_document_and_scalar_ui_are_served()
    {
        var document = await fixture.Client.GetAsync("/openapi/v1.json");
        document.StatusCode.Should().Be(HttpStatusCode.OK);
        var json = await document.Content.ReadAsStringAsync();
        json.Should().Contain("\"openapi\"");

        var scalar = await fixture.Client.GetAsync("/scalar");
        scalar.StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
