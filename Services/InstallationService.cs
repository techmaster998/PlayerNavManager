using System.Text.Json;
using PlayerNavManager.Models;
namespace PlayerNavManager.Services;
internal static class InstallationService
{
    public static InstallationInfo Inspect(string path)
    {
        path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        bool installed = File.Exists(Path.Combine(path, "PlayerNav.lua"));
        bool rollback = File.Exists(Path.Combine(path + ".rollback", "PlayerNav.lua"));
        string version = "Unknown", commit = "Unknown", note = "Read-only inspection.";
        if (installed)
        {
            try
            {
                using var stream = File.OpenRead(Path.Combine(path, ".playernav-version.json"));
                if (stream.Length > 16384) throw new InvalidDataException("Metadata too large.");
                using var doc = JsonDocument.Parse(stream);
                version = doc.RootElement.GetProperty("ref").GetString() ?? "Unknown";
                commit = doc.RootElement.GetProperty("commit").GetString() ?? "Unknown";
                if (commit.Length != 40 || !commit.All(Uri.IsHexDigit))
                    throw new InvalidDataException("Invalid commit SHA.");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or KeyNotFoundException or InvalidOperationException)
            {
                version = commit = "Unknown";
                note = "Metadata unavailable or invalid: " + ex.Message;
            }
        }
        return new(path, installed, version, commit, rollback, note);
    }
}
