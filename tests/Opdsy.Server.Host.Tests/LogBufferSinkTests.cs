using Opdsy.Server.Host.Web;
using Serilog.Events;
using Serilog.Parsing;

namespace Opdsy.Server.Host.Tests;

public sealed class LogBufferSinkTests
{
    [Fact]
    public void Render_writes_string_properties_without_quotes_and_keeps_other_values()
    {
        var template = new MessageTemplateParser().Parse("Executing {Endpoint} with {Count} items and {Missing}");
        var properties = new List<LogEventProperty>
        {
            new("Endpoint", new ScalarValue("HTTP: GET /api/admin/logs")),
            new("Count", new ScalarValue(3)),
        };
        var logEvent = new LogEvent(DateTimeOffset.UnixEpoch, LogEventLevel.Information, null, template, properties);

        Assert.Equal("Executing HTTP: GET /api/admin/logs with 3 items and {Missing}", LogBufferSink.Render(logEvent));
    }
}
