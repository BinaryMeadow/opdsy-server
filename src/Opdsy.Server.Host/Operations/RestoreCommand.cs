using Opdsy.Server.Admin.Backups;
using Opdsy.Server.Data;
using Opdsy.Server.Data.Backups;

namespace Opdsy.Server.Host.Operations;

public static class RestoreCommand
{
    public const string Argument = "restore";
    public const string ConfigDirectoryVariable = "Opdsy__ConfigDirectory";
    public const string BackupDirectoryVariable = "Opdsy__Backup__Directory";

    public static async Task<int> RunAsync(IReadOnlyList<string> args, TextWriter output, TextWriter error, Func<string, string?> environment, TimeProvider time, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(time);
        if (args.Count != 2 || !string.Equals(args[0], Argument, StringComparison.Ordinal))
        {
            await error.WriteLineAsync("Usage: restore <backup file or name>. Stop the server before restoring.");
            return 2;
        }

        var configDirectory = environment(ConfigDirectoryVariable) is { Length: > 0 } configured ? configured : "/config";
        var backup = Locate(args[1], configDirectory, environment(BackupDirectoryVariable));
        if (backup is null)
        {
            await error.WriteLineAsync($"Backup '{args[1]}' was not found.");
            return 1;
        }

        try
        {
            var outcome = await DatabaseBackup.RestoreAsync(backup, DataServiceCollectionExtensions.DatabasePath(configDirectory), time.GetUtcNow(), cancellationToken);
            await output.WriteLineAsync($"Restored {Path.GetFileName(backup)} to {outcome.DatabasePath}.");
            if (outcome.PreviousDatabasePath is not null)
            {
                await output.WriteLineAsync($"The previous database was kept as {outcome.PreviousDatabasePath}.");
            }

            return 0;
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            await error.WriteLineAsync($"Restore failed: {ex.Message}");
            return 1;
        }
    }

    private static string? Locate(string value, string configDirectory, string? backupDirectory)
    {
        if (File.Exists(value))
        {
            return Path.GetFullPath(value);
        }

        if (!DatabaseBackup.IsValidName(value))
        {
            return null;
        }

        var directory = BackupService.ResolveDirectory(backupDirectory, configDirectory);
        var candidate = Path.Combine(directory, value);
        return File.Exists(candidate) ? candidate : null;
    }
}
