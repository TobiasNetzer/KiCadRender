using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using KiCadRender.Models;
using KiCadRender.Services;
using KiCadRender.ViewModels;
using KiCadRender.Views;
using SkiaSharp;
using Xunit;

[assembly: AvaloniaTestApplication(typeof(KiCadRender.Tests.TestApp))]

namespace KiCadRender.Tests;

public static class TestApp
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UseSkia().WithInterFont()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}

/// <summary>Uses the real kicad-cli and a KiCad demo board, so KiCad with its demos must be installed.
/// Tests using it are marked RequiresKiCad; CI has no KiCad and skips them.</summary>
public sealed class Fixture : IDisposable
{
    public string Dir { get; } = Directory.CreateTempSubdirectory("kicadrender-test").FullName;
    public string Cli { get; } = KiCadCli.Find() ?? throw new InvalidOperationException("KiCad is not installed");
    public string Board => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(Cli)!, "..", "share", "kicad", "demos",
        "pic_programmer", "pic_programmer.kicad_pcb"));
    public AppStateStore Store => new(Path.Combine(Dir, "state", "settings.json"));
    public void Dispose() => Directory.Delete(Dir, true);
}

public class CommandTests
{
    [Fact]
    public void Numbers_use_a_decimal_point_in_a_German_locale()
    {
        CultureInfo.CurrentCulture = new CultureInfo("de-DE");
        var args = KiCadCli.BuildArguments(new() { Zoom = 0.8m, RotateX = -22.5m, CustomLights = true, LightTop = 0.25 },
            "b.kicad_pcb", "o.png", 100, 100);
        Assert.Equal("0.8", args[args.IndexOf("--zoom") + 1]);
        Assert.Equal("-22.5,0,0", args[args.IndexOf("--rotate") + 1]);
        Assert.Equal("0.25", args[args.IndexOf("--light-top") + 1]);
    }

    [Fact]
    public void Command_quotes_spaces_and_commas() =>
        Assert.EndsWith("'C:\\My KiCad\\kicad-cli.exe' --rotate '-45,0,45'",
            KiCadCli.FormatCommand("C:\\My KiCad\\kicad-cli.exe", ["--rotate", "-45,0,45"]));
}

public sealed class StoreTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("kicadrender-store").FullName;
    private string SettingsFile => Path.Combine(_dir, "settings.json");
    public void Dispose() => Directory.Delete(_dir, true);

    [Fact]
    public void Damaged_settings_are_backed_up_and_reset()
    {
        File.WriteAllText(SettingsFile, "{ not json");
        var store = new AppStateStore(SettingsFile);
        Assert.Empty(store.Load().Presets);
        Assert.True(store.CanSave);
        Assert.Contains("damaged", store.Problem);
        Assert.Equal("{ not json", File.ReadAllText(SettingsFile + ".bak"));
    }

    [Fact]
    public void Unusable_presets_are_dropped()
    {
        File.WriteAllText(SettingsFile, """
            { "Presets": [ { "Name": "No settings" }, null, { "Name": "Mine", "Settings": { "Zoom": 2 } },
                           { "Name": "Fake", "Settings": {}, "BuiltIn": true } ] }
            """);
        var preset = Assert.Single(new AppStateStore(SettingsFile).Load().Presets);
        Assert.Equal(("Mine", 2m), (preset.Name, preset.Settings.Zoom));

        File.WriteAllText(SettingsFile, """{ "Presets": null }""");
        Assert.Empty(new AppStateStore(SettingsFile).Load().Presets);
    }

    [Fact]
    public void Unreadable_settings_are_never_overwritten()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "File locking is advisory on Linux and macOS");
        File.WriteAllText(SettingsFile, """{ "Presets": [ { "Name": "Mine", "Settings": {} } ] }""");
        var store = new AppStateStore(SettingsFile);
        RenderViewModel vm;
        using (File.Open(SettingsFile, FileMode.Open, FileAccess.Read, FileShare.None))
            vm = new RenderViewModel(store);
        Assert.False(store.CanSave);
        Assert.Contains("Could not read settings", vm.Status);

        vm.NewPresetName = "New";
        vm.SavePresetCommand.Execute(null);
        Assert.Contains("Not saved", vm.Status);
        Assert.Contains("\"Mine\"", File.ReadAllText(SettingsFile));
    }

    [Fact]
    public void A_crash_is_logged_and_reported_once()
    {
        var log = new CrashLog(_dir);
        log.Write(new InvalidOperationException("Something broke"));
        Assert.Contains("Something broke", File.ReadAllText(log.LogPath));

        var vm = new RenderViewModel(new AppStateStore(SettingsFile), log);
        Assert.Contains("closed unexpectedly", vm.Status);
        Assert.DoesNotContain("closed unexpectedly", new RenderViewModel(new AppStateStore(SettingsFile), log).Status);
    }
}

[Trait("Category", "RequiresKiCad")]
public class RenderTests(Fixture f) : IClassFixture<Fixture>
{
    [Theory]
    [InlineData(1920, 1080, "a.png", "transparent")]
    [InlineData(1000, 1000, "b.png", "opaque")]
    [InlineData(100, 64, "c.png", "transparent")]
    [InlineData(801, 603, "d.jpg", "transparent")]
    public async Task Export_has_exact_size_and_background(int w, int h, string file, string background)
    {
        var output = Path.Combine(f.Dir, file);
        await KiCadCli.ExportAsync(f.Cli, new()
        {
            Width = w, Height = h, Quality = "basic", Background = background, RotateX = -45, RotateZ = 45,
            PanX = -0.5m, CustomLights = true, LightElevation = 33.4,
        }, f.Board, output, default);
        using var image = SKBitmap.Decode(output);
        Assert.Equal((w, h), (image.Width, image.Height));
        var jpeg = file.EndsWith(".jpg");
        Assert.Equal(background == "transparent" && !jpeg ? 0 : 255, image.GetPixel(0, 0).Alpha);
        Assert.Equal(jpeg, File.ReadAllBytes(output)[0] == 0xFF);
    }

    [Fact]
    public async Task Failure_reports_the_reason_and_leaves_no_file()
    {
        var output = Path.Combine(f.Dir, "missing.png");
        var ex = await Assert.ThrowsAsync<RenderException>(() =>
            KiCadCli.ExportAsync(f.Cli, new(), Path.Combine(f.Dir, "nope.kicad_pcb"), output, default));
        Assert.DoesNotContain("Usage:", ex.Message);
        Assert.False(File.Exists(output));
    }

    [Fact]
    public async Task Cancel_stops_a_render()
    {
        using var cts = new CancellationTokenSource(300);
        var output = Path.Combine(f.Dir, "cancelled.png");
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => KiCadCli.ExportAsync(f.Cli,
            new() { Width = 3840, Height = 2160 }, f.Board, output, cts.Token));
        Assert.False(File.Exists(output));
    }
}

[Trait("Category", "RequiresKiCad")]
public class WindowTests(Fixture f) : IClassFixture<Fixture>
{
    [AvaloniaFact]
    public async Task Preview_and_batch_export_work_from_the_window()
    {
        var vm = new RenderViewModel(f.Store);
        var window = new RenderWindow { DataContext = vm };
        window.Show();
        Assert.Equal($"KiCad Render {AppInfo.Version}", window.Title);
        vm.SelectedPreset = vm.Presets.First(p => p.Name.StartsWith("Isometric, floor"));
        vm.OpenBoard(f.Board);
        await vm.PreviewAsync(TimeSpan.Zero);
        Assert.NotNull(vm.PreviewImage);
        Assert.False(vm.IsPreviewing);
        Assert.Equal("follow_plot_settings", vm.Settings.Appearance);
        if (Environment.GetEnvironmentVariable("SCREENSHOT") is { } shot)
            window.CaptureRenderedFrame()!.Save(shot);

        (vm.Settings.Width, vm.Settings.Height, vm.Settings.Quality) = (320, 200, "basic");
        await vm.ExportViewsAsync(f.Dir);
        await vm.ExportViewsAsync(f.Dir); // must not overwrite
        Assert.Equal(6, Directory.GetFiles(f.Dir, "pic_programmer_*.png").Length);
        Assert.True(File.Exists(Path.Combine(f.Dir, "pic_programmer_iso-top_2.png")));
        window.Close();
    }

    [AvaloniaFact]
    public void Presets_survive_a_restart()
    {
        var vm = new RenderViewModel(f.Store);
        vm.Settings.Zoom = 2.5m;
        vm.NewPresetName = "Mine";
        vm.SavePresetCommand.Execute(null);

        var again = new RenderViewModel(f.Store);
        again.SelectedPreset = again.Presets.Single(p => p.Name == "Mine");
        Assert.Equal(2.5m, again.Settings.Zoom);
        again.DeletePresetCommand.Execute(null);
        Assert.DoesNotContain(new RenderViewModel(f.Store).Presets, p => p.Name == "Mine");
    }
}
