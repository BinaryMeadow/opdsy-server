using System.Net;

namespace Opdsy.Server.Host.Tests;

public sealed class HostPipelineTests
{
    [Fact]
    public async Task Liveness_endpoint_returns_ok()
    {
        await using var factory = new OpdsyServerFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/health/live", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Unknown_path_returns_problem_details_without_stack_trace()
    {
        await using var factory = new OpdsyServerFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/missing", UriKind.Relative), TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains("\"status\":404", body, StringComparison.Ordinal);
        Assert.DoesNotContain("Exception", body, StringComparison.Ordinal);
        Assert.DoesNotContain(" at ", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Start_up_creates_database_in_config_directory()
    {
        await using var factory = new OpdsyServerFactory();
        using var client = factory.CreateClient();

        Assert.True(File.Exists(Path.Combine(factory.ConfigDirectory, "opdsy.db")));
    }
}
