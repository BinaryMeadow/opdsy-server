using Opdsy.Conformance.Schemas;

namespace Opdsy.Conformance.Checks;

internal interface ICheck
{
    string Id { get; }
    string Title { get; }
    string SpecReference { get; }
    Task<CheckOutcome> RunAsync(CheckContext context, CancellationToken cancellationToken);
}

internal sealed record CheckContext(HttpClient Http, Uri BaseUrl, SchemaValidator Schemas, HttpClient Anonymous, Credentials? Credentials, IReadOnlyList<string> RequiredMediaTypes, string? AtomDump = null);

internal sealed record Credentials(string UserName, string Password)
{
    public override string ToString() => "Credentials { UserName = " + UserName + " }";
}

internal enum CheckStatus
{
    Passed,
    Failed,
    Skipped,
}

internal sealed record CheckOutcome(CheckStatus Status, string? Detail = null)
{
    public static CheckOutcome Pass() => new(CheckStatus.Passed);
    public static CheckOutcome Fail(string detail) => new(CheckStatus.Failed, detail);
}

internal sealed record CheckResult(ICheck Check, CheckOutcome Outcome, TimeSpan Duration);
