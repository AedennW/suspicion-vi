using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Suspicion.Launcher;

/// <summary>Spotify tokens kept only in the user's store, DPAPI-protected for the current Windows user.</summary>
internal sealed class SpotifyTokenData
{
    public string Refresh { get; set; } = string.Empty;
    public string Access { get; set; } = string.Empty;
    public DateTime ExpiresUtc { get; set; }
    // Client ID the token was minted for; empty on tokens written before binding existed.
    public string ClientId { get; set; } = string.Empty;
}

internal static class TokenStore
{
    public static SpotifyTokenData? Load(LauncherPaths paths)
    {
        try
        {
            if (!File.Exists(paths.SpotifyTokenFile))
                return null;
            var protectedBytes = File.ReadAllBytes(paths.SpotifyTokenFile);
            var plain = ProtectedData.Unprotect(protectedBytes, null, DataProtectionScope.CurrentUser);
            var data = JsonSerializer.Deserialize<SpotifyTokenData>(Encoding.UTF8.GetString(plain));
            return data is not null && !string.IsNullOrEmpty(data.Refresh) ? data : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException or JsonException or NotSupportedException or PlatformNotSupportedException)
        {
            return null;
        }
    }

    public static bool Save(LauncherPaths paths, SpotifyTokenData data)
    {
        try
        {
            Directory.CreateDirectory(paths.MusicDir);
            var plain = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(data));
            var protectedBytes = ProtectedData.Protect(plain, null, DataProtectionScope.CurrentUser);
            var tmp = paths.SpotifyTokenFile + ".tmp";
            File.WriteAllBytes(tmp, protectedBytes);
            File.Move(tmp, paths.SpotifyTokenFile, overwrite: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException or NotSupportedException or PlatformNotSupportedException)
        {
            return false;
        }
    }

    public static void Delete(LauncherPaths paths)
    {
        try
        {
            if (File.Exists(paths.SpotifyTokenFile))
                File.Delete(paths.SpotifyTokenFile);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        try
        {
            var tmp = paths.SpotifyTokenFile + ".tmp";
            if (File.Exists(tmp))
                File.Delete(tmp);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    public static bool HasToken(LauncherPaths paths) => Load(paths) is not null;
}
