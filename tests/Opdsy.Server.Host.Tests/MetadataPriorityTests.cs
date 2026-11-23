using Opdsy.Server.Admin.OnlineMetadata;
using Opdsy.Server.Metadata.Online;

namespace Opdsy.Server.Host.Tests;

public sealed class MetadataPriorityTests
{
    [Fact]
    public void Suggestion_comes_from_the_highest_priority_source_that_found_the_same_book()
    {
        var snapshot = Snapshot([MetadataProviderIds.GoogleBooks, MetadataProviderIds.OpenLibrary]);
        var top = Scored(MetadataProviderIds.OpenLibrary, "The Hobbit", 0.95);
        var same = Scored(MetadataProviderIds.GoogleBooks, "The Hobbit", 0.9);
        var other = Scored(MetadataProviderIds.GoogleBooks, "Dune", 0.9);

        Assert.Same(same, MetadataLookupService.Preferred([top, same], top, snapshot));
        Assert.Same(top, MetadataLookupService.Preferred([top, other], top, snapshot));
        Assert.Same(top, MetadataLookupService.Preferred([top, same], top, Snapshot(null)));
    }

    [Fact]
    public void Fields_without_their_own_preference_follow_the_priority()
    {
        var snapshot = Snapshot([MetadataProviderIds.AppleBooks]);

        Assert.Equal(MetadataProviderIds.AppleBooks, snapshot.Preference(MetadataFields.Title)[0]);
        Assert.Equal(MetadataPreferences.Defaults[MetadataFields.Title], Snapshot(null).Preference(MetadataFields.Title));
    }

    private static OnlineMetadataSnapshot Snapshot(IReadOnlyList<string>? priority) =>
        new(true, true, new Dictionary<string, ProviderSnapshot>(), new Dictionary<string, IReadOnlyList<string>>(), false, 0.85, true, priority);

    private static ScoredCandidate Scored(string provider, string title, double score) =>
        new(new MetadataCandidate { Provider = provider, CandidateId = provider + title, Title = title, Authors = ["J.R.R. Tolkien"] }, score, new ScoreBreakdown(1, 1, null, null, 1, false, 0));
}
