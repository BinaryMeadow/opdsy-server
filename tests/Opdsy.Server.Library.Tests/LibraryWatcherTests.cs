using Opdsy.Server.Library.Scanning;
using Opdsy.Server.Testing;

namespace Opdsy.Server.Library.Tests;

public sealed class LibraryWatcherTests
{
    [Fact]
    public async Task Raises_a_debounced_change_for_a_new_file()
    {
        using var directory = new TestDirectory();
        var signalled = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var watcher = new LibraryWatcher(7, directory.Path, TimeSpan.FromMilliseconds(100), TimeProvider.System, id => signalled.TrySetResult(id));
        await Task.Delay(500, TestContext.Current.CancellationToken);

        await File.WriteAllTextAsync(Path.Combine(directory.Path, "new.epub"), "x", TestContext.Current.CancellationToken);

        var completed = await Task.WhenAny(signalled.Task, Task.Delay(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken));
        Assert.Same(signalled.Task, completed);
        Assert.Equal(7, await signalled.Task);
        Assert.Equal(7, watcher.LibraryId);
    }

    [Fact]
    public void Touch_restarts_the_debounce_on_a_manual_clock()
    {
        using var directory = new TestDirectory();
        var clock = new ManualTimeProvider();
        var calls = 0;
        using var watcher = new LibraryWatcher(3, directory.Path, TimeSpan.FromSeconds(5), clock, _ => calls++);

        watcher.Touch();
        clock.Advance(TimeSpan.FromSeconds(4));
        watcher.Touch();
        clock.Advance(TimeSpan.FromSeconds(4));
        Assert.Equal(0, calls);

        clock.Advance(TimeSpan.FromSeconds(2));
        Assert.Equal(1, calls);
    }
}
