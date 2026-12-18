namespace PlayerNavManager.Models;
internal sealed record InstallationInfo(string Path, bool Installed, string Version, string Commit, bool Rollback, string Note);
