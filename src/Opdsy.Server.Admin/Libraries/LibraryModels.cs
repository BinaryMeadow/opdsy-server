using System.Text.Json.Serialization;
using Opdsy.Server.Data.Entities;
using Opdsy.Server.Library.Organisation;
using Opdsy.Server.Library.Scanning;

namespace Opdsy.Server.Admin.Libraries;

public sealed record LibraryRequest(
    string? Name,
    string? Path,
    IReadOnlyList<string>? Include,
    IReadOnlyList<string>? Exclude,
    [property: JsonConverter(typeof(JsonStringEnumConverter<OrganisationMode>))] OrganisationMode? Mode,
    string? Template,
    IReadOnlyList<HybridRuleDefinition>? Rules,
    [property: JsonConverter(typeof(JsonStringEnumConverter<LibraryKind>))] LibraryKind? Kind = null,
    IReadOnlyList<string>? FallbackTemplates = null,
    string? Incoming = null,
    bool? SkipSubfolderMatching = null,
    bool? ExcludeFromAuthors = null);

public sealed record LibraryOrderRequest(IReadOnlyList<int>? Ids);

public sealed record LibraryScanSummary(int Id, DateTimeOffset StartedAt, DateTimeOffset? CompletedAt, int FilesProcessed, int FilesFailed);

public sealed record LibraryCounts(int Publications, int Files, int Missing, int Failed);

public sealed record OpdsLinks(string V2, string V1);

public sealed record LibrarySummary(
    int Id,
    string Name,
    string RootPath,
    string? Path,
    IReadOnlyList<string> Include,
    IReadOnlyList<string> Exclude,
    [property: JsonConverter(typeof(JsonStringEnumConverter<OrganisationMode>))] OrganisationMode Mode,
    [property: JsonConverter(typeof(JsonStringEnumConverter<LibraryKind>))] LibraryKind Kind,
    string? Template,
    IReadOnlyList<string> FallbackTemplates,
    IReadOnlyList<HybridRuleDefinition> Rules,
    string? Incoming,
    string? IncomingPath,
    bool Editable,
    bool IsOffline,
    bool Restricted,
    bool AllowAnonymous,
    bool Scanning,
    bool Queued,
    LibraryCounts Counts,
    LibraryScanSummary? LastScan,
    OpdsLinks Opds,
    string? OfflineReason = null,
    LibraryScanProgress? Progress = null,
    bool SkipSubfolderMatching = false,
    bool ExcludeFromAuthors = false);

public sealed record LibraryScanProgress(
    [property: JsonConverter(typeof(JsonStringEnumConverter<ScanPhase>))] ScanPhase Phase,
    int Processed,
    int Total,
    bool TotalIsExact,
    int Failed,
    DateTimeOffset StartedAt,
    int? SecondsRemaining)
{
    public static LibraryScanProgress? From(ScanProgress? progress) => progress is null
        ? null
        : new(progress.Phase, progress.Processed, progress.Total, progress.TotalIsExact, progress.Failed, progress.StartedAt, progress.SecondsRemaining);
}
