using Opdsy.Server.Library.Paths;
using Opdsy.Server.Testing;

namespace Opdsy.Server.Library.Tests;

public sealed class LibraryRootProbeTests : IDisposable
{
    private readonly TestDirectory directory = new("opdsy-probe-");

    [Fact]
    public void A_folder_the_server_cannot_read_is_reported_as_unreadable()
    {
        if (OperatingSystem.IsWindows() || Environment.UserName == "root")
        {
            return;
        }

        var root = directory.CreateDirectory("locked");
        File.WriteAllText(Path.Combine(root, "book.cbz"), "x");
        File.SetUnixFileMode(root, UnixFileMode.None);
        try
        {
            Assert.Equal(RootState.Unreadable, Probe(root));
        }
        finally
        {
            File.SetUnixFileMode(root, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    [Fact]
    public void A_folder_inside_a_locked_parent_is_reported_as_unreadable()
    {
        if (OperatingSystem.IsWindows() || Environment.UserName == "root")
        {
            return;
        }

        var parent = directory.CreateDirectory("share");
        var root = Directory.CreateDirectory(Path.Combine(parent, "Adult Comics")).FullName;
        File.SetUnixFileMode(parent, UnixFileMode.None);
        try
        {
            Assert.Equal(RootState.Unreadable, Probe(root));
        }
        finally
        {
            File.SetUnixFileMode(parent, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    [Fact]
    public void A_folder_that_does_not_exist_is_reported_as_missing()
    {
        Assert.Equal(RootState.Missing, Probe(directory.Combine("absent")));
    }

    public void Dispose() => directory.Dispose();

    private static RootState Probe(string root) => new LibraryRoot(1, root, [], []).Probe();
}
