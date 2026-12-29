namespace iWebIT.SecureBrowser.AgentClient;

public sealed record UpdateInstallResult(
    bool Installed,
    bool RolledBack,
    string? ErrorCode = null);

public static class AtomicUpdateInstaller
{
    public static UpdateInstallResult Install(
        string stagedPackagePath,
        string targetPackagePath,
        Func<bool> healthCheck,
        string? backupPackagePath = null)
    {
        ArgumentNullException.ThrowIfNull(healthCheck);

        if (string.IsNullOrWhiteSpace(stagedPackagePath) ||
            !File.Exists(stagedPackagePath))
        {
            return new(false, false, "staged_package_not_found");
        }

        if (string.IsNullOrWhiteSpace(targetPackagePath))
            return new(false, false, "target_package_invalid");

        var targetPath = Path.GetFullPath(targetPackagePath);
        var stagedPath = Path.GetFullPath(stagedPackagePath);
        var backupPath = Path.GetFullPath(
            backupPackagePath ?? $"{targetPath}.previous");

        if (string.Equals(targetPath, stagedPath, StringComparison.OrdinalIgnoreCase))
            return new(false, false, "staged_target_same");

        var targetDirectory = Path.GetDirectoryName(targetPath);
        var stagedDirectory = Path.GetDirectoryName(stagedPath);

        if (string.IsNullOrWhiteSpace(targetDirectory) ||
            string.IsNullOrWhiteSpace(stagedDirectory))
        {
            return new(false, false, "package_path_invalid");
        }

        Directory.CreateDirectory(targetDirectory);
        Directory.CreateDirectory(stagedDirectory);

        var hadPrevious = File.Exists(targetPath);

        try
        {
            if (hadPrevious)
                File.Copy(targetPath, backupPath, overwrite: true);

            File.Move(stagedPath, targetPath, overwrite: true);

            if (healthCheck())
                return new(true, false);

            RestoreBackup(targetPath, backupPath, hadPrevious);
            return new(false, true, "health_check_failed");
        }
        catch (IOException)
        {
            RestoreBackup(targetPath, backupPath, hadPrevious);
            return new(false, hadPrevious, "update_replace_failed");
        }
        catch
        {
            RestoreBackup(targetPath, backupPath, hadPrevious);
            return new(false, hadPrevious, "update_install_failed");
        }
    }

    private static void RestoreBackup(
        string targetPath,
        string backupPath,
        bool hadPrevious)
    {
        if (!hadPrevious || !File.Exists(backupPath))
            return;

        File.Move(backupPath, targetPath, overwrite: true);
    }
}
