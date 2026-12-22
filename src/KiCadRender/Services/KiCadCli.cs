using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using KiCadRender.Models;
using SkiaSharp;

namespace KiCadRender.Services;

public class RenderException(string message) : Exception(message);

public static partial class KiCadCli
{
    // KiCad rounds the image down to its ray-tracing block grid (1920x1080 gives 1904x1064 in
    // KiCad 10). The loss measured is always below 40 px, so render this much larger and crop.
    private const int SizePadding = 40;

    public static string? Find()
    {
        var exe = OperatingSystem.IsWindows() ? "kicad-cli.exe" : "kicad-cli";
        var candidates = new List<string>();

        if (OperatingSystem.IsWindows())
        {
            string[] roots =
            [
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "KiCad"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "KiCad"),
            ];
            candidates.AddRange(roots.Where(Directory.Exists)
                .SelectMany(Directory.GetDirectories)
                .OrderByDescending(d => Version.TryParse(Path.GetFileName(d), out var v) ? v : new Version(0, 0))
                .Select(d => Path.Combine(d, "bin", exe)));
        }
        else if (OperatingSystem.IsMacOS())
        {
            candidates.Add("/Applications/KiCad/KiCad.app/Contents/MacOS/kicad-cli");
        }

        candidates.AddRange((Environment.GetEnvironmentVariable("PATH") ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Select(d => Path.Combine(d.Trim('"'), exe)));
        return candidates.FirstOrDefault(File.Exists);
    }

    public static List<string> BuildArguments(RenderSettings s, string board, string output, int width, int height,
        string? qualityOverride = null)
    {
        // Values must be separate arguments: kicad-cli rejects "--rotate=-45,0,45".
        var args = new List<string>
        {
            "pcb", "render",
            "--output", output,
            "--width", width.ToString(CultureInfo.InvariantCulture),
            "--height", height.ToString(CultureInfo.InvariantCulture),
            "--side", s.Side,
            "--background", s.Background,
            "--quality", qualityOverride ?? s.Quality,
            "--zoom", Num(s.Zoom ?? 1),
        };
        AddVector("--rotate", s.RotateX, s.RotateY, s.RotateZ);
        AddVector("--pan", s.PanX, s.PanY, s.PanZ);
        if (!string.IsNullOrWhiteSpace(s.Appearance)) args.AddRange(["--preset", s.Appearance.Trim()]);
        if (s.UseStackupColors) args.Add("--use-board-stackup-colors");
        if (s.Perspective) args.Add("--perspective");
        if (s.Floor) args.Add("--floor");
        if (s.CustomLights)
        {
            args.AddRange(["--light-top", Num(s.LightTop), "--light-bottom", Num(s.LightBottom),
                "--light-side", Num(s.LightSide), "--light-camera", Num(s.LightCamera),
                "--light-side-elevation", ((int)Math.Round(s.LightElevation)).ToString(CultureInfo.InvariantCulture)]);
        }
        args.Add(board);
        return args;

        void AddVector(string name, decimal? x, decimal? y, decimal? z)
        {
            if ((x ?? 0) != 0 || (y ?? 0) != 0 || (z ?? 0) != 0)
                args.AddRange([name, $"{Num(x ?? 0)},{Num(y ?? 0)},{Num(z ?? 0)}"]);
        }
    }

    // Always a decimal point, whatever the system's region settings are.
    private static string Num(decimal v) => v.ToString("0.###", CultureInfo.InvariantCulture);
    private static string Num(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);

    /// <summary>A command line to paste into PowerShell (Windows) or a POSIX shell.</summary>
    public static string FormatCommand(string cli, IEnumerable<string> args)
    {
        var windows = OperatingSystem.IsWindows();
        // Commas are quoted too: PowerShell would turn a bare -45,0,45 into an array.
        string Quote(string a) => SafeArgument().IsMatch(a) ? a : $"'{a.Replace("'", windows ? "''" : "'\\''")}'";
        return (windows ? "& " : "") + string.Join(' ', args.Prepend(cli).Select(Quote));
    }

    [GeneratedRegex(@"^[A-Za-z0-9_\-./:]+$")]
    private static partial Regex SafeArgument();

    /// <summary>Quick render to a PNG. The size may be a little under the requested one.</summary>
    public static Task PreviewAsync(string cli, RenderSettings s, string board, string output, int width, int height,
        CancellationToken ct) =>
        RunAsync(cli, BuildArguments(s, board, output, width, height, "basic"), output, ct);

    /// <summary>Full-quality render at exactly the requested size. Returns the final size.</summary>
    public static async Task<(int Width, int Height)> ExportAsync(string cli, RenderSettings s, string board,
        string output, CancellationToken ct)
    {
        var (width, height) = ((int)(s.Width ?? 1920), (int)(s.Height ?? 1080));
        var jpeg = IsJpeg(output);
        var temp = Path.Combine(Path.GetTempPath(), $"kicadrender-{Guid.NewGuid():N}.png");
        try
        {
            if (jpeg && s.Background != "opaque")
            {
                s = s.Clone();
                s.Background = "opaque"; // JPEG has no transparency
            }
            await RunAsync(cli, BuildArguments(s, board, temp, width + SizePadding, height + SizePadding), temp, ct);
            return await Task.Run(() => CropAndSave(temp, output, width, height, jpeg), ct);
        }
        finally
        {
            File.Delete(temp);
        }
    }

    private static bool IsJpeg(string path) =>
        Path.GetExtension(path).ToLowerInvariant() is ".jpg" or ".jpeg";

    private static (int, int) CropAndSave(string source, string output, int width, int height, bool jpeg)
    {
        using var full = SKBitmap.Decode(source) ?? throw new RenderException("KiCad wrote an unreadable image.");
        width = Math.Min(width, full.Width);
        height = Math.Min(height, full.Height);
        using var cropped = new SKBitmap();
        var left = (full.Width - width) / 2;
        var top = (full.Height - height) / 2;
        if (!full.ExtractSubset(cropped, new SKRectI(left, top, left + width, top + height)))
            throw new RenderException("Could not crop the rendered image.");

        // Encode before opening the target, so an encoding failure never damages an existing file.
        using var data = cropped.Encode(jpeg ? SKEncodedImageFormat.Jpeg : SKEncodedImageFormat.Png, 95)
            ?? throw new RenderException("Could not encode the rendered image.");
        using var file = File.Create(output);
        data.SaveTo(file);
        return (width, height);
    }

    private static async Task RunAsync(string cli, List<string> args, string output, CancellationToken ct)
    {
        var info = new ProcessStartInfo(cli)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        args.ForEach(info.ArgumentList.Add);

        ct.ThrowIfCancellationRequested();
        using var process = Process.Start(info) ?? throw new RenderException("kicad-cli did not start.");
        // Read both pipes while waiting, or a chatty process could block on a full one.
        var stdout = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
        var stderr = process.StandardError.ReadToEndAsync(CancellationToken.None);
        try
        {
            await process.WaitForExitAsync(ct);
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
            await process.WaitForExitAsync(CancellationToken.None);
            throw;
        }

        var log = (await stderr + "\n" + await stdout).Trim();
        if (process.ExitCode != 0 || !File.Exists(output))
        {
            // Argument errors are followed by the whole help text, which only hides the message.
            var usage = log.IndexOf("Usage:", StringComparison.Ordinal);
            if (usage > 0) log = log[..usage].Trim();
            var tail = string.Join('\n', log.Split('\n').TakeLast(4));
            throw new RenderException($"kicad-cli failed (exit code {process.ExitCode}): {tail}");
        }
    }
}
