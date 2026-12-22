using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KiCadRender.Models;
using KiCadRender.Services;

namespace KiCadRender.ViewModels;

public partial class ViewChoice(StandardView view, bool selected) : ObservableObject
{
    public StandardView View { get; } = view;
    public string Name => View.Name;
    [ObservableProperty] private bool _isSelected = selected;
}

public partial class RenderViewModel : ViewModelBase
{
    private const int PreviewSize = 960;

    private readonly AppStateStore _store;
    private readonly AppState _state;
    private CancellationTokenSource? _previewCts;
    private CancellationTokenSource? _exportCts;
    private bool _applyingPreset;
    private bool _previewStale;
    private bool _previewFailed;

    public RenderViewModel() : this(new AppStateStore(), new CrashLog()) { }

    public RenderViewModel(AppStateStore store, CrashLog? crashLog = null)
    {
        _store = store;
        _state = store.Load();
        _cliPath = File.Exists(_state.CliPath) ? _state.CliPath : KiCadCli.Find();
        Presets = new(Preset.Defaults().Concat(_state.Presets));
        Settings.PropertyChanged += OnSettingsChanged;
        SelectedPreset = Presets[0];

        var notices = new List<string>();
        if (crashLog?.TakeCrashNotice() == true)
            notices.Add($"KiCad Render closed unexpectedly last time. Details are in {crashLog.LogPath}.");
        if (store.Problem is { } problem) notices.Add(problem);
        if (CliPath is null) notices.Add("kicad-cli was not found. Choose it on the left (KiCad 9 or later).");
        if (notices.Count > 0) Status = string.Join(" ", notices);
    }

    public string[] Sides { get; } = ["top", "bottom", "front", "back", "left", "right"];
    public string[] Qualities { get; } = ["basic", "high", "user"];
    public string[] Backgrounds { get; } = ["transparent", "opaque"];
    public string[] Appearances { get; } = ["follow_plot_settings", "follow_pcb_editor"];

    public RenderSettings Settings { get; } = new();
    public ObservableCollection<Preset> Presets { get; }
    public ViewChoice[] Views { get; } =
        StandardView.All.Select(v => new ViewChoice(v, v.Name is "top" or "bottom" or "iso-top")).ToArray();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanRender), nameof(HasBoard), nameof(Command))]
    private string? _boardPath;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanRender), nameof(Command))]
    private string? _cliPath;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanRender))]
    private bool _isExporting;

    [ObservableProperty] private bool _isPreviewing;
    [ObservableProperty] private bool _autoPreview = true;
    [ObservableProperty] private bool _overwriteBatch;
    [ObservableProperty] private Bitmap? _previewImage;
    [ObservableProperty] private string _status = "Open or drop a .kicad_pcb file to start.";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(DeletePresetCommand))]
    private Preset? _selectedPreset;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SavePresetCommand))]
    private string? _newPresetName;

    public bool HasBoard => BoardPath is not null;
    public bool CanRender => BoardPath is not null && CliPath is not null && !IsExporting;

    public string Command
    {
        get
        {
            var board = BoardPath ?? "board.kicad_pcb";
            var (w, h) = OutputSize();
            return KiCadCli.FormatCommand(CliPath ?? "kicad-cli",
                KiCadCli.BuildArguments(Settings, board, Path.ChangeExtension(board, ".png"), w, h));
        }
    }

    private (int, int) OutputSize() => ((int)(Settings.Width ?? 1920), (int)(Settings.Height ?? 1080));

    public void OpenBoard(string path)
    {
        if (!path.EndsWith(".kicad_pcb", StringComparison.OrdinalIgnoreCase))
        {
            Status = "That is not a .kicad_pcb file.";
            return;
        }
        if (IsExporting)
        {
            Status = "Wait for the export to finish before opening another board.";
            return;
        }
        BoardPath = path;
        Status = $"Opened {Path.GetFileName(path)}.";
        _ = PreviewAsync(TimeSpan.Zero);
    }

    public void SetCli(string path)
    {
        CliPath = path;
        _state.CliPath = path;
        SaveState();
        _ = PreviewAsync(TimeSpan.Zero);
    }

    partial void OnSelectedPresetChanged(Preset? value)
    {
        if (value is null) return;
        _applyingPreset = true;
        Settings.CopyFrom(value.Settings);
        _applyingPreset = false;
        SettingsUpdated();
    }

    private void OnSettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!_applyingPreset) SettingsUpdated();
    }

    private void SettingsUpdated()
    {
        OnPropertyChanged(nameof(Command));
        if (AutoPreview) _ = PreviewAsync(TimeSpan.FromMilliseconds(500));
    }

    [RelayCommand]
    private void RefreshPreview() => _ = PreviewAsync(TimeSpan.Zero);

    /// <summary>Renders a preview; a newer request replaces one still waiting or running.</summary>
    public async Task PreviewAsync(TimeSpan delay)
    {
        _previewCts?.Cancel();
        _previewStale = true;
        if (!CanRender) return;
        var cts = _previewCts = new CancellationTokenSource();
        var temp = Path.Combine(Path.GetTempPath(), $"kicadrender-{Guid.NewGuid():N}.png");
        try
        {
            await Task.Delay(delay, cts.Token);
            IsPreviewing = true;
            var (w, h) = OutputSize();
            var scale = Math.Min(1.0, (double)PreviewSize / Math.Max(w, h));
            await KiCadCli.PreviewAsync(CliPath!, Settings.Clone(), BoardPath!, temp,
                Math.Max(64, (int)(w * scale)), Math.Max(64, (int)(h * scale)), cts.Token);
            cts.Token.ThrowIfCancellationRequested();
            var old = PreviewImage;
            PreviewImage = new Bitmap(temp);
            old?.Dispose();
            _previewStale = false;
            if (_previewFailed) Status = "Preview updated.";
            _previewFailed = false;
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            if (_previewCts == cts)
            {
                Status = ex.Message;
                _previewFailed = true;
            }
        }
        finally
        {
            if (_previewCts == cts) IsPreviewing = false;
            TryDelete(temp);
        }
    }

    public Task ExportAsync(string output) => ExportAllAsync([(Settings.Clone(), output)]);

    public Task ExportViewsAsync(string folder)
    {
        var name = Path.GetFileNameWithoutExtension(BoardPath);
        var jobs = Views.Where(v => v.IsSelected)
            .Select(v => (v.View.Apply(Settings), BatchPath(Path.Combine(folder, $"{name}_{v.Name}"))))
            .ToList();
        if (jobs.Count > 0) return ExportAllAsync(jobs);
        Status = "Select at least one view first.";
        return Task.CompletedTask;
    }

    private string BatchPath(string stem)
    {
        var path = stem + ".png";
        for (var i = 2; !OverwriteBatch && File.Exists(path); i++) path = $"{stem}_{i}.png";
        return path;
    }

    private async Task ExportAllAsync(IReadOnlyList<(RenderSettings Settings, string Output)> jobs)
    {
        if (!CanRender) return;
        _previewCts?.Cancel();
        IsExporting = true;
        using var cts = _exportCts = new CancellationTokenSource();
        var (cli, board, done) = (CliPath!, BoardPath!, 0);
        try
        {
            var size = (Width: 0, Height: 0);
            foreach (var (settings, output) in jobs)
            {
                Status = $"Exporting {Path.GetFileName(output)} ({done + 1} of {jobs.Count})…";
                size = await KiCadCli.ExportAsync(cli, settings, board, output, cts.Token);
                done++;
            }
            Status = jobs.Count == 1
                ? $"Saved {jobs[0].Output} ({size.Width} × {size.Height})."
                : $"Saved {done} images to {Path.GetDirectoryName(jobs[0].Output)}.";
        }
        catch (OperationCanceledException)
        {
            Status = $"Export cancelled. {done} of {jobs.Count} saved.";
        }
        catch (Exception ex)
        {
            Status = $"{ex.Message} ({done} of {jobs.Count} saved)";
        }
        finally
        {
            _exportCts = null;
            IsExporting = false;
        }
        // Catch up on a preview the export interrupted, or on settings changed meanwhile.
        if (_previewStale && AutoPreview && !cts.IsCancellationRequested) _ = PreviewAsync(TimeSpan.Zero);
    }

    [RelayCommand]
    private void CancelExport() => _exportCts?.Cancel();

    public void Shutdown()
    {
        _previewCts?.Cancel();
        _exportCts?.Cancel();
    }

    private bool CanSavePreset() => !string.IsNullOrWhiteSpace(NewPresetName);

    [RelayCommand(CanExecute = nameof(CanSavePreset))]
    private void SavePreset()
    {
        var name = NewPresetName!.Trim();
        var existing = Presets.FirstOrDefault(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (existing is { BuiltIn: true })
        {
            Status = "That name belongs to a built-in preset. Choose another.";
            return;
        }
        var preset = new Preset(name, Settings.Clone());
        if (existing is not null) Presets.Remove(existing);
        Presets.Add(preset);
        SelectedPreset = preset;
        NewPresetName = "";
        if (SavePresets()) Status = $"Preset “{name}” saved.";
    }

    private bool CanDeletePreset() => SelectedPreset is { BuiltIn: false };

    [RelayCommand(CanExecute = nameof(CanDeletePreset))]
    private void DeletePreset()
    {
        var name = SelectedPreset!.Name;
        Presets.Remove(SelectedPreset);
        SelectedPreset = null;
        if (SavePresets()) Status = $"Preset “{name}” deleted.";
    }

    private bool SavePresets()
    {
        _state.Presets = Presets.Where(p => !p.BuiltIn).ToList();
        return SaveState();
    }

    private bool SaveState()
    {
        if (!_store.CanSave)
        {
            Status = "Not saved: the settings file could not be read at startup. Restart KiCad Render to save again.";
            return false;
        }
        try
        {
            _store.Save(_state);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Status = $"Could not save settings: {ex.Message}";
            return false;
        }
    }

    private static void TryDelete(string path)
    {
        try { File.Delete(path); } catch (IOException) { }
    }
}
