using System.Globalization;
using System.Text;
using Opdsy.Server.Admin.Logs;
using Serilog.Core;
using Serilog.Events;
using Serilog.Parsing;

namespace Opdsy.Server.Host.Web;

public sealed class LogBufferSink(LogBuffer buffer) : ILogEventSink
{
    public void Emit(LogEvent logEvent)
    {
        ArgumentNullException.ThrowIfNull(logEvent);
        var category = logEvent.Properties.TryGetValue("SourceContext", out var source) && source is ScalarValue { Value: string text } ? text : null;
        buffer.Add(logEvent.Timestamp.ToUniversalTime(), logEvent.Level.ToString(), category, Render(logEvent), logEvent.Exception?.GetType().FullName);
    }

    public static string Render(LogEvent logEvent)
    {
        ArgumentNullException.ThrowIfNull(logEvent);
        var builder = new StringBuilder();
        using var writer = new StringWriter(builder, CultureInfo.InvariantCulture);
        foreach (var token in logEvent.MessageTemplate.Tokens)
        {
            if (token is PropertyToken property && logEvent.Properties.TryGetValue(property.PropertyName, out var value) && value is ScalarValue { Value: string plain })
            {
                writer.Write(plain);
            }
            else
            {
                token.Render(logEvent.Properties, writer, CultureInfo.InvariantCulture);
            }
        }

        return builder.ToString();
    }
}
