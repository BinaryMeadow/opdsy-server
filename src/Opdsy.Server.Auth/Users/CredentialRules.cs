namespace Opdsy.Server.Auth.Users;

internal static class CredentialRules
{
    public const int MinimumPasswordLength = 12;
    public const int MaximumPasswordLength = 256;
    public const int MaximumUserNameLength = 64;
    public const int MaximumAppPasswordNameLength = 100;
    public const int MaximumDisplayNameLength = 64;

    public static readonly IReadOnlySet<string> Avatars = new HashSet<string>(StringComparer.Ordinal)
    {
        "cat", "fox", "owl", "bear", "panda", "rabbit", "frog", "penguin", "lion", "koala", "mouse", "whale",
    };

    public static string? ValidateAvatar(string? avatar) =>
        string.IsNullOrEmpty(avatar) || Avatars.Contains(avatar) ? null : "Choose one of the preset avatars.";

    public static string? NormaliseAvatar(string? avatar) => string.IsNullOrEmpty(avatar) ? null : avatar;

    public static bool IsPasswordless(Data.Entities.User user) => user.PasswordHash.Length == 0 && !user.IsAdmin;

    public static string? ValidateDisplayName(string? displayName)
    {
        var trimmed = displayName?.Trim() ?? string.Empty;
        if (trimmed.Length > MaximumDisplayNameLength)
        {
            return $"Display names must be at most {MaximumDisplayNameLength} characters.";
        }

        return trimmed.Any(char.IsControl) ? "Display names must not contain control characters." : null;
    }

    public static string? NormaliseDisplayName(string? displayName) =>
        string.IsNullOrWhiteSpace(displayName) ? null : displayName.Trim();

    public static string? ValidateUserName(string? userName)
    {
        var trimmed = userName?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return "A user name is required.";
        }

        if (trimmed.Length > MaximumUserNameLength)
        {
            return $"User names must be at most {MaximumUserNameLength} characters.";
        }

        if (trimmed.Contains(':', StringComparison.Ordinal) || trimmed.Any(char.IsControl))
        {
            return "User names must not contain colons or control characters.";
        }

        return null;
    }

    public static string? ValidatePassword(string? password)
    {
        if (string.IsNullOrEmpty(password) || password.Length < MinimumPasswordLength)
        {
            return $"Passwords must be at least {MinimumPasswordLength} characters.";
        }

        if (password.Length > MaximumPasswordLength)
        {
            return $"Passwords must be at most {MaximumPasswordLength} characters.";
        }

        if (password.Any(char.IsControl))
        {
            return "Passwords must not contain control characters.";
        }

        return null;
    }

    public static string? ValidateAppPasswordName(string? name)
    {
        var trimmed = name?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return "A device name is required.";
        }

        if (trimmed.Length > MaximumAppPasswordNameLength || trimmed.Any(char.IsControl))
        {
            return $"Device names must be at most {MaximumAppPasswordNameLength} characters with no control characters.";
        }

        return null;
    }
}
