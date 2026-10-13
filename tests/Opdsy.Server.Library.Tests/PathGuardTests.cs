using Opdsy.Server.Library.Paths;
using Opdsy.Server.Testing;

namespace Opdsy.Server.Library.Tests;

public sealed class PathGuardTests : IDisposable
{
    private readonly TestDirectory directory = new("opdsy-guard-");
    private readonly string root;
    private readonly PathGuard guard;

    public PathGuardTests()
    {
        root = directory.CreateDirectory("books");
        Directory.CreateDirectory(Path.Combine(root, "Author"));
        File.WriteAllText(Path.Combine(root, "Author", "book.epub"), "x");
        File.WriteAllText(Path.Combine(root, "caf\u00e9.epub"), "x");
        directory.CreateDirectory("books-evil");
        File.WriteAllText(directory.Combine("secret.txt"), "secret");
        guard = new PathGuard(root);
    }

    [Theory]
    [InlineData("Author/book.epub")]
    [InlineData("Author\\book.epub")]
    [InlineData("Author/../Author/book.epub")]
    [InlineData("Author/./book.epub")]
    [InlineData("Author%2Fbook.epub")]
    public void Paths_inside_the_root_resolve(string request)
    {
        Assert.True(guard.TryResolve(request, out var full));
        Assert.StartsWith(guard.Root, full, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("../secret.txt")]
    [InlineData("Author/../../secret.txt")]
    [InlineData("..\\secret.txt")]
    [InlineData("%2e%2e/secret.txt")]
    [InlineData("%2E%2E%2Fsecret.txt")]
    [InlineData("%252e%252e%252fsecret.txt")]
    [InlineData("Author/%2e%2e/%2e%2e/secret.txt")]
    [InlineData("\uff0e\uff0e/secret.txt")]
    [InlineData("../books-evil/x.epub")]
    [InlineData("/etc/passwd")]
    [InlineData("\\etc\\passwd")]
    [InlineData("%2fetc/passwd")]
    [InlineData("Author/book.epub\0.txt")]
    [InlineData("Author/book.epub%00")]
    [InlineData("")]
    [InlineData("   ")]
    public void Traversal_attempts_are_rejected(string request)
    {
        Assert.False(guard.TryResolve(request, out var full));
        Assert.Null(full);
    }

    [Fact]
    public void Re_entering_the_root_by_name_stays_inside()
    {
        Assert.True(guard.TryResolve("../books/Author/book.epub", out var full));
        Assert.Equal(Path.Combine(guard.Root, "Author", "book.epub"), full);
    }

    [Fact]
    public void Case_variant_of_root_follows_file_system_case_rules()
    {
        var accepted = guard.TryResolve("../BOOKS/Author/book.epub", out _);

        Assert.Equal(guard.IsCaseInsensitive, accepted);
    }

    [Fact]
    public void Nfd_request_matches_nfc_root_comparison()
    {
        var decomposed = "cafe\u0301.epub";

        Assert.True(guard.TryResolve(decomposed, out var full));
        Assert.StartsWith(guard.Root, full, StringComparison.Ordinal);
    }

    [Fact]
    public void Symlink_escaping_the_root_is_rejected()
    {
        File.CreateSymbolicLink(Path.Combine(root, "escape.epub"), directory.Combine("secret.txt"));
        Directory.CreateSymbolicLink(Path.Combine(root, "outside"), directory.Path);

        Assert.False(guard.TryResolve("escape.epub", out _));
        Assert.False(guard.TryResolve("outside/secret.txt", out _));
        Assert.False(guard.Contains(Path.Combine(root, "escape.epub")));
    }

    [Fact]
    public void Symlink_inside_the_root_resolves_to_its_target()
    {
        File.CreateSymbolicLink(Path.Combine(root, "alias.epub"), Path.Combine(root, "Author", "book.epub"));

        Assert.True(guard.TryResolve("alias.epub", out var full));
        Assert.Equal(Path.Combine(guard.Root, "Author", "book.epub"), full);
    }

    [Fact]
    public void Symlink_loops_are_rejected()
    {
        File.CreateSymbolicLink(Path.Combine(root, "loop-a"), Path.Combine(root, "loop-b"));
        File.CreateSymbolicLink(Path.Combine(root, "loop-b"), Path.Combine(root, "loop-a"));

        Assert.False(guard.TryResolve("loop-a", out _));
    }

    [Fact]
    public void Root_given_through_a_symlink_is_canonicalised()
    {
        var link = directory.Combine("link-to-books");
        Directory.CreateSymbolicLink(link, root);

        var linked = new PathGuard(link);

        Assert.Equal(guard.Root, linked.Root);
        Assert.True(linked.TryResolve("Author/book.epub", out _));
    }

    [Fact]
    public void Contains_checks_absolute_paths()
    {
        Assert.True(guard.Contains(Path.Combine(root, "Author", "book.epub")));
        Assert.True(guard.Contains(root));
        Assert.False(guard.Contains(directory.Combine("secret.txt")));
        Assert.False(guard.Contains("relative/path"));
        Assert.False(guard.Contains(""));
    }

    public void Dispose() => directory.Dispose();
}
