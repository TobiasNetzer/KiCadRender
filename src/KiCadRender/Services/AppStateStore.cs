using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using KiCadRender.Models;

namespace KiCadRender.Services;

public class AppState
{
    public string? CliPath { get; set; }
    public List<Preset> Presets { get; set; } = [];
}

/// <summary>Stores user presets and the kicad-cli path as JSON.</summary>
public class AppStateStore(string? path = null)
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    private readonly string _path = path ?? Path.Combine(AppInfo.DataFolder, "settings.json");

    /// <summary>What went wrong in the last <see cref="Load"/>, for the status line; null if nothing did.</summary>
    public string? Problem { get; private set; }

    /// <summary>
    /// False when the settings file exists but could not be read: saving would replace the user's presets with the
    /// few made in this session.
    /// </summary>
    public bool CanSave { get; private set; } = true;

    public AppState Load()
    {
        (Problem, CanSave) = (null, true);
        AppState? state;
        try
        {
            if (!File.Exists(_path)) return new();
            state = JsonSerializer.Deserialize<AppState>(File.ReadAllText(_path));
        }
        catch (JsonException)
        {
            try
            {
                File.Copy(_path, _path + ".bak", overwrite: true); // keep it for manual repair
                Problem = $"The settings file was damaged and has been reset. The old one is kept as {_path}.bak.";
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                CanSave = false;
                Problem = $"The settings file {_path} is damaged and could not be backed up, so settings are not saved this session.";
            }
            return new();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            CanSave = false;
            Problem = $"Could not read settings ({ex.Message}). They are not saved this session, so your presets stay as they are.";
            return new();
        }

        state ??= new();
        // A hand-edited file can hold entries the app cannot use; selecting one would fail
        state.Presets = (state.Presets ?? [])
            .Where(p => !string.IsNullOrWhiteSpace(p?.Name) && p.Settings is not null && !p.BuiltIn)
            .ToList();
        return state;
    }

    public void Save(AppState state)
    {
        if (!CanSave) throw new InvalidOperationException("Settings could not be read at startup and are not saved.");
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        // Write a temporary file and swap it in, so a crash or full disk never leaves a half-written settings file
        var temp = _path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(state, Options));
        File.Move(temp, _path, overwrite: true);
    }
}
