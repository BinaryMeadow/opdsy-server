using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Opdsy.Server.Auth;
using Opdsy.Server.Auth.Audit;
using Opdsy.Server.Auth.Users;

namespace Opdsy.Server.Admin.Voices;

public static class VoiceEndpoints
{
    public static void Map(RouteGroupBuilder admin)
    {
        ArgumentNullException.ThrowIfNull(admin);
        admin.MapGet("/voices", async (VoiceService voices, CancellationToken ct) => TypedResults.Ok(await voices.StatusAsync(ct)));
        admin.MapPost("/voices/{packId}", StartPack);
        admin.MapDelete("/voices/{packId}", RemovePackAsync);
        admin.MapPost("/voices/{packId}/{voiceId}", InstallVoiceAsync);
        admin.MapDelete("/voices/{packId}/{voiceId}", RemoveVoiceAsync);
        admin.MapPut("/voices/default", SetDefaultAsync);
    }

    private static IResult StartPack(string packId, HttpContext context, VoiceService voices) =>
        voices.StartPackInstall(packId, AuditActor.From(context)) switch
        {
            VoicePackStartResult.Started => Results.Accepted(),
            VoicePackStartResult.Busy => Problem("A voice pack is already being installed.", StatusCodes.Status409Conflict, "Busy"),
            _ => Problem("Voice pack not found.", StatusCodes.Status404NotFound, "Not found"),
        };

    private static async Task<IResult> RemovePackAsync(string packId, HttpContext context, VoiceService voices, IAuditLog audit, CancellationToken ct)
    {
        switch (await voices.RemovePackAsync(packId, ct))
        {
            case VoiceRemoveResult.Removed:
                await audit.WriteAsync(new AuditEntry(AuditEventTypes.VoicePackRemoved, AuditActor.From(context), $"Removed the {packId} voice pack."), ct);
                return Results.NoContent();
            case VoiceRemoveResult.Busy:
                return Problem("Wait for the current voice pack download to finish.", StatusCodes.Status409Conflict, "Busy");
            default:
                return Problem("Voice pack not installed.", StatusCodes.Status404NotFound, "Not found");
        }
    }

    private static async Task<IResult> InstallVoiceAsync(string packId, string voiceId, HttpContext context, VoiceService voices, IAuditLog audit, CancellationToken ct)
    {
        switch (await voices.InstallVoiceAsync(packId, voiceId, ct))
        {
            case VoiceInstallResult.Installed:
                await audit.WriteAsync(new AuditEntry(AuditEventTypes.VoiceInstalled, AuditActor.From(context), $"Installed the {packId}/{voiceId} voice."), ct);
                return Results.NoContent();
            case VoiceInstallResult.UnknownVoice:
                return Problem("Voice not found.", StatusCodes.Status404NotFound, "Not found");
            case VoiceInstallResult.PackMissing:
                return Problem("Download the voice pack for this language first.", StatusCodes.Status409Conflict, "Voice pack missing");
            case VoiceInstallResult.DownloadFailed:
                return Problem("The voice could not be downloaded. Check the server can reach github.com.", StatusCodes.Status502BadGateway, "Download failed");
            default:
                return Problem("The downloaded voice failed verification and was discarded.", StatusCodes.Status502BadGateway, "Verification failed");
        }
    }

    private static async Task<IResult> RemoveVoiceAsync(string packId, string voiceId, HttpContext context, VoiceService voices, IAuditLog audit, CancellationToken ct)
    {
        if (!voices.RemoveVoice(packId, voiceId))
        {
            return Problem("Voice not installed.", StatusCodes.Status404NotFound, "Not found");
        }

        await audit.WriteAsync(new AuditEntry(AuditEventTypes.VoiceRemoved, AuditActor.From(context), $"Removed the {packId}/{voiceId} voice."), ct);
        return Results.NoContent();
    }

    private static async Task<IResult> SetDefaultAsync(DefaultVoiceRequest? request, HttpContext context, VoiceService voices, IAuditLog audit, CancellationToken ct)
    {
        if (request is null || !await voices.SetDefaultVoiceAsync(request.Voice, ct))
        {
            return Problem("Choose a voice that is downloaded.", StatusCodes.Status400BadRequest, "Invalid voice");
        }

        await audit.WriteAsync(new AuditEntry(AuditEventTypes.DefaultVoiceChanged, AuditActor.From(context), $"Set the default reading voice to {request.Voice ?? "automatic"}."), ct);
        return Results.NoContent();
    }

    private static ProblemHttpResult Problem(string detail, int status, string title) => TypedResults.Problem(detail, statusCode: status, title: title);
}
