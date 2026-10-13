namespace Opdsy.Server.Library.Organisation.Import;

public interface IFileMover
{
    void Move(string source, string target);
}

public sealed class FileMover : IFileMover
{
    public void Move(string source, string target) => File.Move(source, target, overwrite: false);
}

public sealed record OrganisationActor(string? UserName, string? RemoteAddress);

public sealed record OrganisationError(int StatusCode, string Message)
{
    public static OrganisationError NotFound(string message) => new(404, message);

    public static OrganisationError Invalid(string message) => new(400, message);

    public static OrganisationError Conflict(string message) => new(409, message);
}

public sealed record OrganisationResult<T>(T? Value, OrganisationError? Error);
