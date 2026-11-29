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

    [Fact]
    public void Book_matched_to_a_source_is_compared_with_that_source_first()
    {
        var top = Scored(MetadataProviderIds.GoogleBooks, "The Hobbit", 0.95);
        var weaker = Scored(MetadataProviderIds.AppleBooks, "The Hobbit", 0.7);
        var same = Scored(MetadataProviderIds.AppleBooks, "The Hobbit (Illustrated)", 0.4);
        var pin = new MetadataLookupService.MatchPin(MetadataProviderIds.AppleBooks, same.Candidate.CandidateId);

        Assert.Same(same, MetadataLookupService.PinnedMatch([top, weaker, same], pin, 0.5));
        Assert.Same(weaker, MetadataLookupService.PinnedMatch([top, weaker], pin, 0.5));
        Assert.Null(MetadataLookupService.PinnedMatch([top, weaker], pin, 0.85));
        Assert.Null(MetadataLookupService.PinnedMatch([top, weaker], null, 0.5));
    }

    [Fact]
    public void Automatic_matching_keeps_the_pinned_source_and_falls_back_when_it_has_no_answer()
    {
        var top = Scored(MetadataProviderIds.GoogleBooks, "The Hobbit", 0.95);
        var pinned = Scored(MetadataProviderIds.AppleBooks, "The Hobbit", 0.9);
        var pin = new MetadataLookupService.MatchPin(MetadataProviderIds.AppleBooks, "other");

        Assert.Same(pinned, MetadataLookupService.AutoFillBest([top, pinned], pin, 0.85));
        Assert.Same(top, MetadataLookupService.AutoFillBest([top], pin, 0.85));
        Assert.Null(MetadataLookupService.AutoFillBest([Scored(MetadataProviderIds.GoogleBooks, "Dune", 0.6)], pin, 0.85));
    }

    private static OnlineMetadataSnapshot Snapshot(IReadOnlyList<string>? priority) =>
        new(true, true, new Dictionary<string, ProviderSnapshot>(), new Dictionary<string, IReadOnlyList<string>>(), false, 0.85, true, priority);

    private static ScoredCandidate Scored(string provider, string title, double score) =>
        new(new MetadataCandidate { Provider = provider, CandidateId = provider + title, Title = title, Authors = ["J.R.R. Tolkien"] }, score, new ScoreBreakdown(1, 1, null, null, 1, false, 0));
}
