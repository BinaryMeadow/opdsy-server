using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Opdsy.Server.Auth.Audit;
using Opdsy.Server.Data;
using Opdsy.Server.Data.Entities;

namespace Opdsy.Server.Auth.Users;

public interface ISetupService
{
    Task<bool> IsSetupRequiredAsync(CancellationToken cancellationToken);

    Task<ServiceResult<UserSummary>> CreateFirstAdministratorAsync(string? userName, string? password, string? displayName, AuditActor actor, string auditType, CancellationToken cancellationToken);
}

internal sealed class SetupService(
    IServiceScopeFactory scopeFactory,
    IPasswordHasher<User> hasher,
    TimeProvider time,
    IAuditLog audit) : ISetupService, IDisposable
{
    public const string AlreadyCompleted = "Setup has already been completed.";

    private readonly SemaphoreSlim gate = new(1, 1);

    public async Task<bool> IsSetupRequiredAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OpdsyDbContext>();
        return !await db.Users.AnyAsync(u => u.IsAdmin, cancellationToken);
    }

    public async Task<ServiceResult<UserSummary>> CreateFirstAdministratorAsync(
        string? userName,
        string? password,
        string? displayName,
        AuditActor actor,
        string auditType,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        var invalid = CredentialRules.ValidateUserName(userName) ?? CredentialRules.ValidatePassword(password) ?? CredentialRules.ValidateDisplayName(displayName);
        if (invalid is not null)
        {
            return ServiceResult.Invalid<UserSummary>(invalid);
        }

        var result = await CreateAsync(userName!.Trim(), password!, CredentialRules.NormaliseDisplayName(displayName), cancellationToken);
        if (result.Succeeded)
        {
            var created = result.Value!;
            await audit.WriteAsync(new AuditEntry(auditType, actor with { UserId = created.Id, UserName = created.UserName }), cancellationToken);
        }
        else
        {
            await audit.WriteAsync(new AuditEntry(AuditEventTypes.SetupRejected, actor, result.Error!.Message), cancellationToken);
        }

        return result;
    }

    private async Task<ServiceResult<UserSummary>> CreateAsync(string userName, string password, string? displayName, CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<OpdsyDbContext>();
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            if (await db.Users.AnyAsync(u => u.IsAdmin, cancellationToken))
            {
                return ServiceResult.Conflict<UserSummary>(AlreadyCompleted);
            }

            if (await db.Users.AnyAsync(u => u.UserName == userName, cancellationToken))
            {
                return ServiceResult.Conflict<UserSummary>("A user with that name already exists.");
            }

            var user = new User { UserName = userName, DisplayName = displayName, PasswordHash = string.Empty, IsAdmin = true, CreatedAt = time.GetUtcNow() };
            user.PasswordHash = hasher.HashPassword(user, password);
            db.Users.Add(user);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return ServiceResult.Ok<UserSummary>(UserService.Summarise(user));
        }
        finally
        {
            gate.Release();
        }
    }

    public void Dispose() => gate.Dispose();
}
