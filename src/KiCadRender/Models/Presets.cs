using System.Collections.Generic;

namespace KiCadRender.Models;

public record Preset(string Name, RenderSettings Settings, bool BuiltIn = false)
{
    public override string ToString() => Name;

    public static IEnumerable<Preset> Defaults()
    {
        yield return new("Top, transparent", new(), true);
        yield return new("Isometric, transparent",
            new() { RotateX = -45, RotateZ = 45 }, true);
        yield return new("Isometric, floor and shadows",
            new() { RotateX = -45, RotateZ = 45, Perspective = true, Floor = true, Background = "opaque", Zoom = 0.8m }, true);
    }
}

/// <summary>A standard camera view for batch export.</summary>
public record StandardView(string Name, string Side, decimal X, decimal Y, decimal Z)
{
    public static readonly StandardView[] All =
    [
        new("top", "top", 0, 0, 0),
        new("bottom", "bottom", 0, 0, 0),
        new("front", "front", 0, 0, 0),
        new("back", "back", 0, 0, 0),
        new("left", "left", 0, 0, 0),
        new("right", "right", 0, 0, 0),
        new("iso-top", "top", -45, 0, 45),
        new("iso-bottom", "bottom", -45, 0, 45),
    ];

    /// <summary>Same look, different camera. Pan is reset because it belongs to the old view.</summary>
    public RenderSettings Apply(RenderSettings source)
    {
        var s = source.Clone();
        s.Side = Side;
        (s.RotateX, s.RotateY, s.RotateZ) = (X, Y, Z);
        (s.PanX, s.PanY, s.PanZ) = (0, 0, 0);
        return s;
    }
}
