namespace Opdsy.Server.Host;

public static class HealthProbe
{
    public const string Argument = "healthcheck";

    public static async Task<int> RunAsync(string? portSetting)
    {
        var port = int.TryParse(portSetting, out var value) ? value : 8080;
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
        try
        {
            using var response = await http.GetAsync(new Uri($"http://127.0.0.1:{port}/health/live"));
            return response.IsSuccessStatusCode ? 0 : 1;
        }
        catch (HttpRequestException)
        {
            return 1;
        }
        catch (TaskCanceledException)
        {
            return 1;
        }
    }
}
