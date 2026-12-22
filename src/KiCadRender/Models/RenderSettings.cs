using CommunityToolkit.Mvvm.ComponentModel;

namespace KiCadRender.Models;

/// <summary>Everything that affects the look of a render. Serialized as-is for presets.</summary>
public partial class RenderSettings : ObservableObject
{
    [ObservableProperty] private string _side = "top";
    [ObservableProperty] private decimal? _rotateX = 0;
    [ObservableProperty] private decimal? _rotateY = 0;
    [ObservableProperty] private decimal? _rotateZ = 0;
    [ObservableProperty] private decimal? _zoom = 1;
    [ObservableProperty] private decimal? _panX = 0;
    [ObservableProperty] private decimal? _panY = 0;
    [ObservableProperty] private decimal? _panZ = 0;
    [ObservableProperty] private bool _perspective;

    [ObservableProperty] private decimal? _width = 1920;
    [ObservableProperty] private decimal? _height = 1080;
    [ObservableProperty] private string _quality = "high";
    [ObservableProperty] private string _background = "transparent";
    [ObservableProperty] private bool _floor;

    [ObservableProperty] private string? _appearance = "follow_plot_settings";
    [ObservableProperty] private bool _useStackupColors;

    // When off, KiCad's own lighting is used.
    [ObservableProperty] private bool _customLights;
    [ObservableProperty] private double _lightTop = 0.5;
    [ObservableProperty] private double _lightBottom = 0.5;
    [ObservableProperty] private double _lightSide = 0.5;
    [ObservableProperty] private double _lightCamera = 0.5;
    [ObservableProperty] private double _lightElevation = 60;

    public RenderSettings Clone()
    {
        var copy = new RenderSettings();
        copy.CopyFrom(this);
        return copy;
    }

    public void CopyFrom(RenderSettings other)
    {
        foreach (var p in typeof(RenderSettings).GetProperties())
            if (p is { CanRead: true, CanWrite: true })
                p.SetValue(this, p.GetValue(other));
    }
}
