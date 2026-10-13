using Opdsy.Server.Library.Paths;
using Opdsy.Server.Testing;

namespace Opdsy.Server.Library.Tests;

public sealed class FileIdentityTests : IDisposable
{
    private readonly TestDirectory directory = new("opdsy-identity-");

    [Fact]
    public async Task Rename_and_move_keep_identity_but_edits_do_not()
    {
        var original = directory.Combine("a.epub");
        await File.WriteAllBytesAsync(original, new EpubBuilder().Build(), TestContext.Current.CancellationToken);
        var before = await FileIdentity.ComputeAsync(original, TestContext.Current.CancellationToken);

        var moved = Path.Combine(directory.CreateDirectory("sub"), "renamed.epub");
        File.Move(original, moved);
        var after = await FileIdentity.ComputeAsync(moved, TestContext.Current.CancellationToken);

        await File.AppendAllTextAsync(moved, "x", TestContext.Current.CancellationToken);
        var edited = await FileIdentity.ComputeAsync(moved, TestContext.Current.CancellationToken);

        Assert.Equal(before, after);
        Assert.NotEqual(before, edited);
        Assert.Equal(64, before.ContentHash.Length);
    }

    [Fact]
    public async Task Same_length_different_content_differs()
    {
        using var a = new MemoryStream([1, 2, 3]);
        using var b = new MemoryStream([1, 2, 4]);

        var first = await FileIdentity.ComputeAsync(a, TestContext.Current.CancellationToken);
        var second = await FileIdentity.ComputeAsync(b, TestContext.Current.CancellationToken);

        Assert.Equal(first.Length, second.Length);
        Assert.NotEqual(first.ContentHash, second.ContentHash);
    }

    public void Dispose() => directory.Dispose();
}
