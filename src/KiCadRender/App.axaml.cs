using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using KiCadRender.ViewModels;
using KiCadRender.Views;

namespace KiCadRender;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var vm = new RenderViewModel();
            desktop.MainWindow = new RenderWindow { DataContext = vm };
            if (desktop.Args is [var board, ..]) vm.OpenBoard(System.IO.Path.GetFullPath(board));
        }

        base.OnFrameworkInitializationCompleted();
    }
}
