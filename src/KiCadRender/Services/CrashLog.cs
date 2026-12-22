using System;
using System.IO;
using System.Runtime.InteropServices;

namespace KiCadRender.Services;

/// <summary>
/// Writes unhandled exceptions to crash.log, so a crash leaves something to report. The next start shows a notice once.
/// </summary>
public class CrashLog(string? folder = null)
{
    private const long MaxLogSize = 1_000_000;

    private readonly string _folder = folder ?? AppInfo.DataFolder;

    public string LogPath => Path.Combine(_folder, "crash.log");
    private string MarkerPath => Path.Combine(_folder, "crashed");

    public void Write(Exception ex)
    {
        try
        {
            Directory.CreateDirectory(_folder);
            // Start over instead of growing forever; the newest crash is the one that matters
            if (File.Exists(LogPath) && new FileInfo(LogPath).Length > MaxLogSize) File.Delete(LogPath);
            File.AppendAllText(LogPath,
                $"=== {DateTime.Now:yyyy-MM-dd HH:mm:ss}, KiCad Render {AppInfo.Version}, {RuntimeInformation.OSDescription}"
                + Environment.NewLine + ex + Environment.NewLine + Environment.NewLine);
            File.WriteAllText(MarkerPath, "");
        }
        catch (Exception)
        {
            // The app is going down already and there is nowhere else to report to
        }
    }

    /// <summary>True once after a crash, then false until the next one.</summary>
    public bool TakeCrashNotice()
    {
        if (!File.Exists(MarkerPath)) return false;
        try
        {
            File.Delete(MarkerPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
        return true;
    }
}
