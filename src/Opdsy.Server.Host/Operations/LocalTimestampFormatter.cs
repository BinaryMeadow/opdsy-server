using System.Globalization;
using Serilog.Events;
using Serilog.Formatting;
using Serilog.Formatting.Compact;

namespace Opdsy.Server.Host.Operations;

public sealed class LocalTimestampFormatter(TimeProvider time) : ITextFormatter
{
    private const string TimestampPrefix = "{\"@t\":\"";
    private readonly RenderedCompactJsonFormatter inner = new();

    public void Format(LogEvent logEvent, TextWriter output)
    {
        ArgumentNullException.ThrowIfNull(logEvent);
        ArgumentNullException.ThrowIfNull(output);
        using var buffer = new StringWriter(CultureInfo.InvariantCulture);
        inner.Format(logEvent, buffer);
        var text = buffer.ToString();
        var end = text.StartsWith(TimestampPrefix, StringComparison.Ordinal) ? text.IndexOf('"', TimestampPrefix.Length) : -1;
        if (end < 0)
        {
            output.Write(text);
            return;
        }

        var local = TimeZoneInfo.ConvertTime(logEvent.Timestamp, time.LocalTimeZone);
        output.Write(TimestampPrefix);
        output.Write(local.ToString("yyyy-MM-dd'T'HH:mm:ss.fffffffzzz", CultureInfo.InvariantCulture));
        output.Write(text.AsSpan(end));
    }
}
