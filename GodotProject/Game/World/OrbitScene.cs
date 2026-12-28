using System;
using Godot;

namespace GameLogic;

/// <summary>Self-contained sample artwork. Loading a world requires no external image files.</summary>
public partial class OrbitScene : Node2D
{
    [Export] public bool Training { get; set; }
    private bool _orbits = true;
    private static readonly Vector2 Center = new(912, 364);
    // Only two immutable textures, shared across every visit to the same world.
    private static readonly ImageTexture?[] Planets = new ImageTexture?[2];
    internal static void Clear()
    {
        foreach (var texture in Planets) texture?.Dispose();
        Array.Clear(Planets);
    }
    private readonly Vector2[] _arc = new Vector2[161];

    public void DrawOrbits(bool enabled)
    {
        _orbits = enabled;
        QueueRedraw();
    }

    public override void _Draw()
    {
        DrawRect(new Rect2(0, 0, 1280, 720), new Color("091320"));
        Color accent = new(Training ? "ffa275" : "61f2da");
        Color haze = new(Training ? "582e43" : "10425a");
        for (int i = 88; i > 0; --i)
            DrawCircle(Center, i * 8, new Color(haze, 0.025f));

        var random = new Random(Training ? 56 : 37);
        for (int i = 0; i < 820; i++)
        {
            // Keep the same seeded sequence without relying on CoreCLR's ConvertToIntegerNative intrinsic.
            int x = (int)(random.NextDouble() * 1280), y = (int)(random.NextDouble() * 720);
            float a = random.NextSingle() * (x < 520 ? 0.15f : 0.7f);
            DrawCircle(new Vector2(x, y), i % 14 == 0 ? 1.5f : 0.7f, new Color("cfeaff", a));
        }

        // Brand mark and connection lights stay outside the interactive layer.
        var mint = new Color("5ee4cf");
        DrawColoredPolygon(new[] { new Vector2(66, 46), new Vector2(103, 46), new Vector2(97, 54), new Vector2(72, 54) }, mint);
        DrawColoredPolygon(new[] { new Vector2(76, 58), new Vector2(93, 58), new Vector2(84, 73) }, mint);
        DrawCircle(new Vector2(949, 56), 4, mint);
        DrawCircle(new Vector2(77, 674), 4, mint);
        if (_orbits)
        {
            Orbit(337, 128, -0.37f, 0, MathF.Tau, new Color(accent, 0.34f), 1.2f);
            Orbit(307, 246, 0.69f, 0, MathF.Tau, new Color(accent, 0.17f), 1);
            Orbit(283, 91, -0.37f, MathF.PI, MathF.Tau, new Color(accent, 0.8f), 2.1f);
        }
        float radius = Training ? 150 : 177;
        for (int i = 40; i > 0; --i)
            DrawCircle(Center, radius + i * 1.8f, new Color(accent, 0.009f));
        var planet = Planets[Training ? 1 : 0] ??= MakePlanet(Training);
        DrawTextureRect(planet, new Rect2(Center - Vector2.One * radius, Vector2.One * 2 * radius), false);
        DrawArc(Center, radius, 2.77f, 5.27f, 112, new Color(accent, 0.84f), 2, true);

        if (_orbits)
        {
            Orbit(283, 91, -0.37f, 0, MathF.PI, new Color(accent, 0.94f), 2.1f);
            Orbit(294, 97, -0.37f, 0.29f, 2.83f, new Color(accent, 0.34f), 3);
            var point = Center + RotatePoint(283 * MathF.Cos(2.39f), 91 * MathF.Sin(2.39f), -0.37f);
            DrawCircle(point, 17, new Color(accent, 0.16f));
            DrawCircle(point, 8, accent);
            DrawCircle(point, 4, Colors.White);
        }

        var moon = Training ? new Vector2(687, 232) : new Vector2(1129, 186);
        DrawCircle(moon, 24, new Color("ffc687"));
        DrawCircle(moon + new Vector2(4, 3), 21, new Color("d78252"));
        DrawCircle(moon + new Vector2(7, 5), 18, new Color("84494b"));
        foreach (var point in new Vector2[] { new(641, 306), new(1123, 526), new(755, 161), new(1187, 366) })
        {
            DrawLine(point - Vector2.Right * 4, point + Vector2.Right * 4, new Color("cbe6ff"));
            DrawLine(point - Vector2.Down * 6, point + Vector2.Down * 6, new Color("cbe6ff"));
        }
    }

    private static Vector2 RotatePoint(float x, float y, float angle)
    {
        float sin = MathF.Sin(angle), cos = MathF.Cos(angle);
        return new Vector2(x * cos - y * sin, x * sin + y * cos);
    }

    private void Orbit(float width, float height, float tilt, float start, float end, Color color, float thickness)
    {
        var points = _arc;
        for (int i = 0; i < points.Length; ++i)
        {
            float angle = start + (end - start) * i / (points.Length - 1);
            points[i] = Center + RotatePoint(width * MathF.Cos(angle), height * MathF.Sin(angle), tilt);
        }
        DrawPolyline(points, color, thickness, true);
    }

    private static ImageTexture MakePlanet(bool warm)
    {
        const int size = 448;
        var data = new byte[size * size * 4];
        var dark = new Color(warm ? "291d38" : "091a37");
        var middle = new Color(warm ? "d85d57" : "178ea6");
        var light = new Color(warm ? "ffda90" : "91f6db");
        var rng = new Random(123);
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float u = (x + 0.5f) * 2 / size - 1, v = (y + 0.5f) * 2 / size - 1;
            float depth = 1 - u * u - v * v;
            if (depth <= 0) continue;
            float z = MathF.Sqrt(depth);
            float latitude = 0.34f * u + 0.92f * v - 0.32f * z;
            float wave = latitude * 30 + 0.9f * MathF.Sin(u * 9 + z * 6) + 0.35f * MathF.Sin(v * 31 + z * 14);
            float bands = MathF.Sin(wave) * 0.085f + MathF.Sin(wave * 3.1f) * 0.036f + rng.NextSingle() * 0.06f;
            float sun = Math.Clamp(0.12f - u * 0.66f - v * 0.69f + z * 0.21f, 0, 1);
            float t = Math.Clamp(sun * (0.85f + bands), 0, 1);
            var color = dark.Lerp(middle, Math.Min(1, t * 1.62f)).Lerp(light, t * t);
            color = color.Lerp(light, MathF.Pow(1 - z, 3) * (0.25f + sun * 0.7f));
            int offset = (y * size + x) * 4;
            data[offset] = (byte)color.R8;
            data[offset + 1] = (byte)color.G8;
            data[offset + 2] = (byte)color.B8;
            data[offset + 3] = 255;
        }
        using var image = Image.CreateFromData(size, size, false, Image.Format.Rgba8, data);
        return ImageTexture.CreateFromImage(image);
    }
}
