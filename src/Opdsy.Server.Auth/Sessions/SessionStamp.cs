using System.Security.Cryptography;
using System.Text;

namespace Opdsy.Server.Auth.Sessions;

internal static class SessionStamp
{
    public static string For(string passwordHash) =>
        Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(passwordHash)).AsSpan(0, 12));
}
