using System.Globalization;
using Microsoft.Extensions.Hosting;
using Opdsy.Server.Admin.Settings;

namespace Opdsy.Server.Admin.Logs;

public sealed record LogRetentionStatus(int? Capacity, int DefaultCapacity, int EffectiveCapacity);

public sealed record LogRetentionRequest(int? Capacity);

public sealed class LogRetentionService(LogBuffer buffer, AdminSettingsStore settings) : IHostedService
{
    public const string CapacityKey = "logs.capacity";

    public static bool IsValidCapacity(int? value) => value is null || LogBuffer.IsValidCapacity(value.Value);

    public async Task<int?> CapacityAsync(CancellationToken cancellationToken) =>
        int.TryParse(await settings.GetStringAsync(CapacityKey, cancellationToken), NumberStyles.None, CultureInfo.InvariantCulture, out var value) && LogBuffer.IsValidCapacity(value)
            ? value
            : null;

    public async Task<LogRetentionStatus> StatusAsync(CancellationToken cancellationToken) =>
        new(await CapacityAsync(cancellationToken), LogBuffer.DefaultCapacity, buffer.Capacity);

    public async Task SetCapacityAsync(int? value, CancellationToken cancellationToken)
    {
        if (!IsValidCapacity(value))
        {
            throw new ArgumentOutOfRangeException(nameof(value), value, $"The log size must be between {LogBuffer.MinCapacity} and {LogBuffer.MaxCapacity} messages.");
        }

        await settings.SetStringAsync(CapacityKey, value?.ToString(CultureInfo.InvariantCulture), cancellationToken);
        buffer.Resize(value ?? LogBuffer.DefaultCapacity);
    }

    public async Task StartAsync(CancellationToken cancellationToken) =>
        buffer.Resize(await CapacityAsync(cancellationToken) ?? LogBuffer.DefaultCapacity);

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
