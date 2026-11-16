using System.Numerics;

namespace UmlTool.Rendering;

/// <summary>
/// Nézetablak: képernyő = (világ − eltolás) × nagyítás × DPI-skála.
/// A nagyítás a kurzor körül történik.
/// </summary>
public sealed class Viewport
{
    public const float MinZoom = 0.10f;
    public const float MaxZoom = 4.00f;

    public Vector2 Offset { get; set; }
    public float Zoom { get; private set; } = 1f;
    public float DpiScale { get; set; } = 1f;

    /// <summary>Képernyőpixel / világegység. A találatvizsgálat tűrései ebből számolódnak át.</summary>
    public float Scale => Zoom * DpiScale;

    public Vector2 WorldToScreen(Vector2 world) => (world - Offset) * Scale;
    public Vector2 ScreenToWorld(Vector2 screen) => screen / Scale + Offset;

    /// <summary>Nagyítás úgy, hogy a kurzor alatti világpont a helyén marad.</summary>
    public void ZoomAt(Vector2 screenPoint, float factor)
    {
        var anchor = ScreenToWorld(screenPoint);
        Zoom = Math.Clamp(Zoom * factor, MinZoom, MaxZoom);
        Offset = anchor - screenPoint / Scale;
    }

    public void Pan(Vector2 screenDelta) => Offset -= screenDelta / Scale;

    public static Vector2 SnapToGrid(Vector2 world, float grid = 8f) =>
        new(MathF.Round(world.X / grid) * grid, MathF.Round(world.Y / grid) * grid);
}
