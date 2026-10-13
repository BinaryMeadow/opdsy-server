using System.Net;

namespace Opdsy.Conformance.Checks;

internal sealed class HealthLiveCheck : ICheck
{
    public string Id => "server.health.live";
    public string Title => "Liveness endpoint answers 200";
    public string SpecReference => "10.5";

    public async Task<CheckOutcome> RunAsync(CheckContext context, CancellationToken cancellationToken)
    {
        using var response = await context.Http.GetAsync(new Uri(context.BaseUrl, "health/live"), cancellationToken);
        return response.StatusCode == HttpStatusCode.OK
            ? CheckOutcome.Pass()
            : CheckOutcome.Fail($"Expected 200, got {(int)response.StatusCode}.");
    }
}
