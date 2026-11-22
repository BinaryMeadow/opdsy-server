namespace Opdsy.Server.Data;

public interface IConfiguredLibraries
{
    IReadOnlySet<int>? ConfiguredIds { get; }
}
