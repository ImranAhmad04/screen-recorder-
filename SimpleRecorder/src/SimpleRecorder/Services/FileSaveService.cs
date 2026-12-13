using System.IO;

namespace SimpleRecorder.Services;

public static class FileSaveService
{
    public static string DefaultFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "Simple Recorder");

    public static string GeneratePath(string folder)
    {
        if (string.IsNullOrWhiteSpace(folder))
            throw new InvalidOperationException("Save folder path is invalid.");

        Directory.CreateDirectory(folder);

        // Verify write permission before starting a long capture session.
        string probeFile = Path.Combine(folder, $".write_test_{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(probeFile, string.Empty);
        }
        finally
        {
            if (File.Exists(probeFile))
                File.Delete(probeFile);
        }

        string baseName = $"Recording_{DateTime.Now:yyyy-MM-dd_HH-mm-ss}";
        string path = Path.Combine(folder, baseName + ".mp4");

        int suffix = 1;
        while (File.Exists(path))
            path = Path.Combine(folder, $"{baseName}_{suffix++}.mp4");

        return path;
    }

    public static bool HasEnoughSpace(string folder, long requiredBytes = 500L * 1024 * 1024)
    {
        try
        {
            string? root = Path.GetPathRoot(Path.GetFullPath(folder));
            if (string.IsNullOrEmpty(root)) return true;

            var drive = new DriveInfo(root);
            return !drive.IsReady || drive.AvailableFreeSpace > requiredBytes;
        }
        catch
        {
            return true;
        }
    }
}
