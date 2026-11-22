using System.Text;
using Opdsy.Server.Data.Entities;
using Opdsy.Server.Library.Configuration;
using Opdsy.Server.Library.Organisation;
using Opdsy.Server.Library.Organisation.Import;
using Opdsy.Server.Library.Paths;
using Opdsy.Server.Testing;

namespace Opdsy.Server.Library.Tests;

public sealed class OrganisationRuleTests
{
    private static readonly OrganisationFields Tolkien = new("The Hobbit", "J. R. R. Tolkien", "Middle-earth", "en", 1937, "epub", ["Fantasy", "Classic"]);

    [Theory]
    [InlineData("Plain Title", "Plain Title")]
    [InlineData("a/b\\c", "a_b_c")]
    [InlineData("..", "Untitled")]
    [InlineData("../../etc/passwd", "_.._etc_passwd")]
    [InlineData("...hidden", "hidden")]
    [InlineData("trailing dots... ", "trailing dots")]
    [InlineData("CON", "_CON")]
    [InlineData("nul.txt", "_nul.txt")]
    [InlineData("Com1", "_Com1")]
    [InlineData("LPT\u00b9", "_LPT\u00b9")]
    [InlineData("CONSOLE", "CONSOLE")]
    [InlineData("tab\tand\nnew\u0000line", "tab and new line")]
    [InlineData("zero\u200bwidth", "zero width")]
    [InlineData("what? <now>: \"quoted\" | star*", "what_ _now__ _quoted_ _ star_")]
    [InlineData("   ", "Untitled")]
    [InlineData(null, "Untitled")]
    public void Sanitise_produces_safe_segments(string? value, string expected)
    {
        Assert.Equal(expected, SafePathSegment.Sanitise(value));
    }

    [Fact]
    public void Sanitise_normalises_unicode_and_limits_length_on_character_boundaries()
    {
        var decomposed = "Cafe\u0301";
        var emoji = string.Concat(Enumerable.Repeat("\U0001F600", 60));

        Assert.Equal("Caf\u00e9", SafePathSegment.Sanitise(decomposed));
        var truncated = SafePathSegment.Sanitise(emoji);
        Assert.Equal(120, Encoding.UTF8.GetByteCount(truncated));
        Assert.Equal(30, truncated.Length / 2);
        Assert.True(Encoding.UTF8.GetByteCount(SafePathSegment.Sanitise(new string('x', 500) + " ")) <= SafePathSegment.MaxBytes);
    }

    [Theory]
    [InlineData("{author}/{series}/{title}")]
    [InlineData("{language}/{author}/{year} - {title} [{format}]")]
    [InlineData(" {title} ")]
    public void Valid_templates_parse(string template)
    {
        ArgumentNullException.ThrowIfNull(template);
        Assert.True(PathTemplate.TryParse(template, isFileTemplate: true, out var parsed, out var error), error);
        Assert.Equal(template.Trim(), parsed!.Text);
    }

    [Theory]
    [InlineData(null, "must not be empty")]
    [InlineData("", "must not be empty")]
    [InlineData("{author}", "must contain {title}")]
    [InlineData("{author}\\{title}", "backslashes")]
    [InlineData("/{title}", "must not start or end")]
    [InlineData("{author}//{title}", "must not start or end")]
    [InlineData("../{title}", "'..'")]
    [InlineData("{publisher}/{title}", "Unknown placeholder '{publisher}'")]
    [InlineData("{author/{title}", "without a matching '}'")]
    [InlineData("author}/{title}", "without a matching '{'")]
    [InlineData("a/b/c/d/e/f/g/h/i/j/{title}", "more than 10 segments")]
    [InlineData("{title}\u0001", "control characters")]
    public void Invalid_templates_are_rejected_with_a_reason(string? template, string reason)
    {
        Assert.False(PathTemplate.TryParse(template, isFileTemplate: true, out _, out var error));
        Assert.Contains(reason, error, StringComparison.Ordinal);
        Assert.Throws<ArgumentException>(() => PathTemplate.Parse(template));
    }

    [Fact]
    public void Overlong_templates_are_rejected()
    {
        Assert.False(PathTemplate.TryParse(new string('a', 501) + "{title}", true, out _, out var error));
        Assert.Contains("longer than 500", error, StringComparison.Ordinal);
    }

    [Fact]
    public void Fallback_templates_apply_in_order_when_fields_are_missing()
    {
        var template = PathTemplate.Parse("{author}/{series}/{title}").WithFallbacks([PathTemplate.Parse("{author}/{title}"), PathTemplate.Parse("Unsorted/{title}")]);
        var standalone = Tolkien with { Series = null };
        var anonymous = Tolkien with { Series = null, Author = null };

        Assert.Equal(["J. R. R. Tolkien", "Middle-earth", "The Hobbit"], template.Expand(Tolkien));
        Assert.Equal(["J. R. R. Tolkien", "The Hobbit"], template.Expand(standalone));
        Assert.Equal(["Unsorted", "The Hobbit"], template.Expand(anonymous));
        Assert.Equal(["Unsorted"], template.ExpandFolders(anonymous));
    }

    [Fact]
    public void The_last_fallback_applies_when_no_template_is_complete()
    {
        var template = PathTemplate.Parse("{series}/{title}").WithFallbacks([PathTemplate.Parse("{language}/{year}/{title}")]);
        var bare = new OrganisationFields("Dune", null, null, null, null, null, []);

        Assert.Equal(["Dune"], template.Expand(bare));
    }

    [Fact]
    public void Templates_expand_fields_and_drop_empty_folders()
    {
        var template = PathTemplate.Parse("{language}/{author}/{series}/{year} - {title} [{format}]");
        var bare = new OrganisationFields(null, null, null, null, null, null, []);

        Assert.Equal(["en", "J. R. R. Tolkien", "Middle-earth", "1937 - The Hobbit [epub]"], template.Expand(Tolkien));
        Assert.Equal(["Unknown author", " - Untitled []".Trim()], template.Expand(bare));
        Assert.Equal(["en", "J. R. R. Tolkien", "Middle-earth"], template.ExpandFolders(Tolkien));
        Assert.Equal(["Fantasy"], PathTemplate.Parse("Fantasy", isFileTemplate: false).ExpandFolders(Tolkien));
    }

    [Fact]
    public void Hostile_metadata_never_escapes_the_template()
    {
        var template = PathTemplate.Parse("{author}/{series}/{title}");
        var hostile = new OrganisationFields("../../../../etc/passwd", "..", "CON", null, null, null, []);

        var segments = template.Expand(hostile);

        Assert.Equal(["_CON", "_.._.._.._etc_passwd"], segments);
        var root = new PathGuard(Path.GetTempPath());
        Assert.True(ImportPaths.IsSafeTarget(root, string.Join('/', segments) + ".epub"));
    }

    [Fact]
    public void Fields_come_from_metadata_and_match_case_insensitively()
    {
        var metadata = new Metadata.BookMetadata
        {
            Title = "Dune",
            Language = "en",
            Published = new DateOnly(1965, 8, 1),
            Contributors = [new Metadata.BookContributor("Ian Editor", "editor"), new Metadata.BookContributor("Frank Herbert", "author")],
            Subjects = [new Metadata.BookSubject("Science Fiction"), new Metadata.BookSubject(" ")],
        };

        var fields = OrganisationFields.From(metadata, "x/Dune.EPUB");

        Assert.Equal(("Dune", "Frank Herbert", "en", "1965", "epub"), (fields.Value("title"), fields.Value("author"), fields.Value("language"), fields.Value("year"), fields.Value("format")));
        Assert.Equal(["Science Fiction"], fields.Tags);
        Assert.Null(fields.Value("series"));
        Assert.Null(fields.Value("unknown"));
        Assert.True(fields.Matches("tag", "science fiction"));
        Assert.True(fields.Matches("author", " FRANK HERBERT "));
        Assert.False(fields.Matches("series", "Dune"));
    }

    [Fact]
    public void Hybrid_rules_match_directory_scope_and_fields()
    {
        var byAuthor = Rule(directory: "Comics", groupBy: "{series}");
        var flatten = Rule(field: "tag", value: "fantasy", flatten: true);
        var scoped = Rule(directory: "Inbox", field: "language", value: "fr", groupBy: "French/{author}");

        Assert.True(byAuthor.AppliesTo("Comics", Tolkien));
        Assert.True(byAuthor.AppliesTo("Comics/Marvel", Tolkien));
        Assert.False(byAuthor.AppliesTo("Comicsx", Tolkien));
        Assert.Equal("Comics/Middle-earth", byAuthor.FolderFor(Tolkien));
        Assert.True(flatten.AppliesTo("anything/at/all", Tolkien));
        Assert.Equal("", flatten.FolderFor(Tolkien));
        Assert.False(scoped.AppliesTo("Inbox", Tolkien));
        Assert.True(scoped.AppliesTo("Inbox", Tolkien with { Language = "FR" }));
        Assert.Equal("Inbox/French/J. R. R. Tolkien", scoped.FolderFor(Tolkien));
    }

    [Theory]
    [InlineData(null, null, null, "{author}", false, "needs a Directory, a Field or both")]
    [InlineData("../up", null, null, "{author}", false, "not a relative path")]
    [InlineData("/abs", null, null, "{author}", false, "not a relative path")]
    [InlineData(null, "colour", "red", "{author}", false, "needs a Field of")]
    [InlineData(null, "tag", null, "{author}", false, "needs a Field of")]
    [InlineData("a", null, null, null, false, "exactly one of GroupBy or Flatten")]
    [InlineData("a", null, null, "{author}", true, "exactly one of GroupBy or Flatten")]
    [InlineData("a", null, null, "{nope}", false, "invalid GroupBy")]
    public void Invalid_hybrid_rules_are_rejected(string? directory, string? field, string? value, string? groupBy, bool flatten, string reason)
    {
        var definition = new HybridRuleDefinition { Directory = directory, Field = field, Value = value, GroupBy = groupBy, Flatten = flatten };

        Assert.Contains(reason, definition.Validate(), StringComparison.Ordinal);
    }

    [Fact]
    public void Organisation_settings_are_validated_per_mode()
    {
        var options = new LibraryOptions { BooksDirectory = "/srv/books" };
        options.Libraries.Add(new LibraryDefinition { Name = "Managed", Path = "managed", Mode = OrganisationMode.Managed, Template = "{author}" });
        options.Libraries.Add(new LibraryDefinition { Name = "Plain", Path = "plain", Template = "{title}" });
        options.Libraries.Add(new LibraryDefinition { Name = "RuleSet", Path = "ruleset", Rules = [new HybridRuleDefinition { Directory = "x", Flatten = true }] });
        options.Libraries.Add(new LibraryDefinition { Name = "Hybrid", Path = "hybrid", Mode = OrganisationMode.Hybrid, Rules = [new HybridRuleDefinition()] });
        options.Libraries.Add(new LibraryDefinition { Name = "Odd", Path = "odd", Mode = (OrganisationMode)42 });

        var failures = new LibraryOptionsValidator().Validate(null, options).Failures!.ToList();

        Assert.Contains(failures, f => f.Contains("'Managed' needs a valid Template", StringComparison.Ordinal));
        Assert.Contains(failures, f => f.Contains("'Plain' sets Template, which", StringComparison.Ordinal));
        Assert.Contains(failures, f => f.Contains("'RuleSet' sets Rules", StringComparison.Ordinal));
        Assert.Contains(failures, f => f.Contains("'Hybrid' rule 0 needs a Directory", StringComparison.Ordinal));
        Assert.Contains(failures, f => f.Contains("'Odd' has an unknown Mode", StringComparison.Ordinal));
    }

    [Fact]
    public void Valid_organisation_settings_resolve()
    {
        var options = new LibraryOptions { BooksDirectory = "/srv/books" };
        options.Libraries.Add(new LibraryDefinition { Name = "Managed", Path = "managed", Mode = OrganisationMode.Managed, Template = "{author}/{title}" });
        options.Libraries.Add(new LibraryDefinition
        {
            Name = "Hybrid",
            Path = "hybrid",
            Mode = OrganisationMode.Hybrid,
            Rules = [new HybridRuleDefinition { Directory = "\\Comics\\", GroupBy = "{series}" }, new HybridRuleDefinition { Field = " Tag ", Value = " Fantasy ", Flatten = true }],
        });

        Assert.True(new LibraryOptionsValidator().Validate(null, options).Succeeded);
        var resolved = options.ResolveLibraries();
        Assert.Equal("{author}/{title}", resolved[0].Organisation.Template!.Text);
        Assert.Equal(new HybridRule("Comics", null, null, resolved[1].Organisation.Rules[0].GroupBy, false), resolved[1].Organisation.Rules[0]);
        Assert.Equal(("tag", "Fantasy", true), (resolved[1].Organisation.Rules[1].Field, resolved[1].Organisation.Rules[1].Value, resolved[1].Organisation.Rules[1].Flatten));
    }

    [Fact]
    public void Natural_folders_group_audiobook_tracks_under_their_book()
    {
        Assert.Equal("", FolderResolver.NaturalFolder("book.epub"));
        Assert.Equal("a/b", FolderResolver.NaturalFolder("a/b/book.epub"));
        Assert.Equal("Audio", FolderResolver.NaturalFolder("Audio/Some Book/01.mp3"));
    }

    [Theory]
    [InlineData("a/b.epub", true)]
    [InlineData("../b.epub", false)]
    [InlineData("a/../../b.epub", false)]
    [InlineData("/etc/passwd", false)]
    [InlineData("a\\b.epub", false)]
    [InlineData("a//b.epub", false)]
    [InlineData("./b.epub", false)]
    [InlineData("", false)]
    public void Import_targets_must_stay_inside_the_root(string target, bool safe)
    {
        using var directory = new TestDirectory("opdsy-guard-");
        Assert.Equal(safe, ImportPaths.IsSafeTarget(new PathGuard(directory.Path), target));
    }

    [Fact]
    public void Import_targets_through_a_link_that_leaves_the_root_are_refused()
    {
        using var directory = new TestDirectory("opdsy-guard-");
        var root = directory.CreateDirectory("root");
        var outside = directory.CreateDirectory("outside");
        Directory.CreateSymbolicLink(Path.Combine(root, "escape"), outside);

        Assert.False(ImportPaths.IsSafeTarget(new PathGuard(root), "escape/book.epub"));
        Assert.Null(ImportPaths.Resolve(new PathGuard(root), "escape/book.epub"));
        Assert.False(ImportPaths.IsSafeTarget(new PathGuard(root), new string('a', 1025)));
    }

    private static HybridRule Rule(string? directory = null, string? field = null, string? value = null, string? groupBy = null, bool flatten = false) =>
        new HybridRuleDefinition { Directory = directory, Field = field, Value = value, GroupBy = groupBy, Flatten = flatten }.ToRule();
}
