using System.Text.Json;
using Microsoft.Extensions.Options;
using Opdsy.Server.Library.Configuration;

namespace Opdsy.Server.Admin.Transfer;

public sealed class PendingTransferStore(IOptions<LibraryOptions> options) : IDisposable
{
    public const string DirectoryName = "transfer";
    public const string FileName = "pending.json";
    private readonly SemaphoreSlim gate = new(1, 1);

    public string FilePath => Path.Combine(options.Value.ConfigDirectory, DirectoryName, FileName);

    public void Dispose() => gate.Dispose();

    public async Task<int> CountAsync(CancellationToken cancellationToken)
    {
        var pending = await ReadAsync(cancellationToken);
        return pending.Count;
    }

    public async Task<PendingTransfer> ReadAsync(CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            return await LoadAsync(cancellationToken);
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task MergeAsync(PendingTransfer additions, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(additions);
        if (additions.IsEmpty)
        {
            return;
        }

        await gate.WaitAsync(cancellationToken);
        try
        {
            var current = await LoadAsync(cancellationToken);
            await SaveAsync(new PendingTransfer([.. current.Metadata, .. additions.Metadata], [.. current.Progress, .. additions.Progress]) { Favourites = [.. current.Favourites, .. additions.Favourites], Annotations = [.. current.Annotations, .. additions.Annotations] }, cancellationToken);
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task<PendingTransfer> ProcessAsync(Func<PendingTransfer, Task<PendingTransfer>> apply, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(apply);
        await gate.WaitAsync(cancellationToken);
        try
        {
            var current = await LoadAsync(cancellationToken);
            if (current.IsEmpty)
            {
                return current;
            }

            var remaining = await apply(current);
            await SaveAsync(remaining, cancellationToken);
            return remaining;
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task<PendingTransfer> LoadAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(FilePath))
        {
            return PendingTransfer.Empty;
        }

        try
        {
            await using var stream = File.OpenRead(FilePath);
            return await JsonSerializer.DeserializeAsync(stream, TransferJsonContext.Default.PendingTransfer, cancellationToken) ?? PendingTransfer.Empty;
        }
        catch (JsonException)
        {
            return PendingTransfer.Empty;
        }
    }

    private async Task SaveAsync(PendingTransfer value, CancellationToken cancellationToken)
    {
        if (value.IsEmpty)
        {
            File.Delete(FilePath);
            return;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        var temporary = FilePath + ".tmp";
        await using (var stream = File.Create(temporary))
        {
            await JsonSerializer.SerializeAsync(stream, value, TransferJsonContext.Default.PendingTransfer, cancellationToken);
        }

        File.Move(temporary, FilePath, overwrite: true);
    }
}
