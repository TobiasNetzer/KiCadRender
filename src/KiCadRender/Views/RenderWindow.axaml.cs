using System;
using System.IO;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using KiCadRender.Services;
using KiCadRender.ViewModels;

namespace KiCadRender.Views;

public partial class RenderWindow : Window
{
    public RenderWindow()
    {
        InitializeComponent();
        Title = $"KiCad Render {AppInfo.Version}";
        AddHandler(DragDrop.DragOverEvent, (_, e) =>
            e.DragEffects = e.DataTransfer.Contains(DataFormat.File) ? DragDropEffects.Copy : DragDropEffects.None);
        AddHandler(DragDrop.DropEvent, (_, e) =>
        {
            if (e.DataTransfer.TryGetFiles()?.FirstOrDefault()?.TryGetLocalPath() is { } path) Vm.OpenBoard(path);
        });
    }

    private RenderViewModel Vm => (RenderViewModel)DataContext!;

    protected override void OnClosed(EventArgs e)
    {
        Vm.Shutdown();
        base.OnClosed(e);
    }

    private async void OpenBoard_Click(object? sender, RoutedEventArgs e)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new()
        {
            Title = "Open board",
            FileTypeFilter = [new("KiCad board") { Patterns = ["*.kicad_pcb"] }],
        });
        if (files.FirstOrDefault()?.TryGetLocalPath() is { } path) Vm.OpenBoard(path);
    }

    private async void ChooseCli_Click(object? sender, RoutedEventArgs e)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new()
        {
            Title = "Choose kicad-cli",
            FileTypeFilter = [new("kicad-cli") { Patterns = ["kicad-cli*"] }],
        });
        if (files.FirstOrDefault()?.TryGetLocalPath() is { } path) Vm.SetCli(path);
    }

    private async void Export_Click(object? sender, RoutedEventArgs e)
    {
        var file = await StorageProvider.SaveFilePickerAsync(new()
        {
            Title = "Export render",
            SuggestedFileName = Path.GetFileNameWithoutExtension(Vm.BoardPath) + ".png",
            DefaultExtension = "png",
            FileTypeChoices =
            [
                new("PNG image") { Patterns = ["*.png"] },
                new("JPEG image") { Patterns = ["*.jpg", "*.jpeg"] },
            ],
        });
        if (file?.TryGetLocalPath() is { } path) await Vm.ExportAsync(path);
    }

    private async void ExportViews_Click(object? sender, RoutedEventArgs e)
    {
        var folders = await StorageProvider.OpenFolderPickerAsync(new() { Title = "Export views to folder" });
        if (folders.FirstOrDefault()?.TryGetLocalPath() is { } path) await Vm.ExportViewsAsync(path);
    }

    private async void CopyCommand_Click(object? sender, RoutedEventArgs e)
    {
        if (Clipboard is null) return;
        await Clipboard.SetTextAsync(Vm.Command);
        Vm.Status = "Command copied.";
    }
}
