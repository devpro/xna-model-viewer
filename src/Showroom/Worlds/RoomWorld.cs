using System.Security.Cryptography;
using System.Text;
using Microsoft.Xna.Framework;
using ModelViewer.Scene;
using Showroom.Drawing;
using Showroom.Lighting;
using Showroom.Loading;

namespace Showroom.Worlds;

/// <summary>
/// What the renderer needs to know about a scene of PBRT, beside its file.
/// </summary>
public sealed record RoomStyle
{
    /// <summary>
    /// Gets the place that the reflections are seen from, or nothing for one in front of the camera of the author.
    /// </summary>
    public Vector3? Center { get; init; }

    /// <summary>
    /// Gets how far two samples of the light are from each other.
    /// </summary>
    public float Detail { get; init; } = 0.03f;

    public float Exposure { get; init; } = 1;

    public float Saturation { get; init; } = 1.05f;

    public float ShadowRange { get; init; } = 30;

    /// <summary>
    /// Changes a surface that this renderer would not show well.
    /// </summary>
    public Func<ModelMaterial, ModelMaterial>? Tune { get; init; }
}

/// <summary>
/// Shows a scene that was made for a slow and exact renderer, with the light of its author computed once.
/// </summary>
public static class RoomWorld
{
    private const int SkySize = 1024;

    private static CancellationTokenSource s_current = new();

    public static World Load(string path, RoomStyle style)
    {
        var world = new World();
        var scene = PbrtReader.Load(path);
        if (style.Tune is { } tune)
        {
            var tuned = new Dictionary<ModelMaterial, ModelMaterial>(ReferenceEqualityComparer.Instance);
            scene = scene with
            {
                Model = Shapes.Dress(scene.Model, part =>
                {
                    if (!tuned.TryGetValue(part.Material, out var material))
                    {
                        material = tune(part.Material);
                        tuned[part.Material] = material;
                    }

                    return material;
                })
            };
        }

        var center = style.Center ?? scene.Eye + scene.Forward;
        var solver = new LightSolver(scene, style.Detail, center);
        // reads the light again only for the same scene, with the same colors
        var key = FormattableString.Invariant($"{Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)))} {center} {style.Detail} {GetColors(scene.Model)}");
        // leaves the room that was opened before, because two of them would share the computer
        var current = new CancellationTokenSource();
        Interlocked.Exchange(ref s_current, current).Cancel();
        var light = LightFile.Get(Path.ChangeExtension(path, ".light"), key, solver.SampleCount, () => solver.Solve(current.Token));
        var model = solver.Dress(light);
        world.Props.Add(new Prop(model, Matrix.Identity));
        world.Around = light.Around;
        foreach (var material in model.Materials)
        {
            // lets the sun through the windows, and through the panels that stand for the sky
            world.Looks[material] = new Look { HasShadow = material.Transmission <= 0 && material.Emissive == Vector3.Zero };
        }

        if (scene.Sky is { } sky)
        {
            (world.SkyBox, world.SkyLight) = PaintSky(sky);
        }

        var sun = scene.Suns.FirstOrDefault();
        // starts with the view that the author chose
        world.IsFilm = true;
        world.Shots.Add(new Shot(scene.Eye, scene.Eye + (scene.Forward * 3), scene.Forward * 0.4f));
        world.WalkSpeed = 1.5f;
        world.Mood = new Mood
        {
            Sun = sun?.Direction ?? Vector3.Up,
            SunColor = (sun?.Color ?? Vector3.Zero) / MathF.PI,
            Zenith = Vector3.Zero,
            Horizon = Vector3.Zero,
            Ground = Vector3.Zero,
            Fog = Vector3.Zero,
            FogDensity = 0,
            Exposure = style.Exposure * scene.Exposure,
            Saturation = style.Saturation,
            ShadowRange = style.ShadowRange,
            ShadowStrength = sun is null ? 0 : 1,
            ShadeRadius = 0.12f,
            Glow = 0.015f
        };
        return world;
    }

    private static string GetColors(ModelScene model)
    {
        var text = string.Join('|', model.Materials.Select(material => FormattableString.Invariant($"{material.Name} {material.Color} {material.Emissive} {material.LeafColor} {material.Transmission}")));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }

    // draws the sky on the sides of a box, because the renderer shows no other
    private static (IReadOnlyList<ModelImage> Sides, float Light) PaintSky(SkyImage sky)
    {
        // keeps the clouds below white, and lets a sun in the image burn
        const float Light = 4;
        var sides = new ModelImage[WorldRenderer.Sides.Length];
        Parallel.For(0, sides.Length, i =>
        {
            var (center, right, down) = WorldRenderer.Sides[i];
            var pixels = new Color[SkySize * SkySize];
            for (var j = 0; j < pixels.Length; j++)
            {
                var (x, y) = ((((j % SkySize) + 0.5f) / SkySize * 2) - 1, (((j / SkySize) + 0.5f) / SkySize * 2) - 1);
                var direction = center + (right * x) + (down * y);
                var color = sky.Get(direction) / Light;
                if (direction.Y < 0.03f)
                {
                    // goes on with the horizon, where the image of a sky is black below it
                    var horizon = sky.Get(direction with { Y = 0.03f }) / Light;
                    color = color.LengthSquared() < horizon.LengthSquared() * 1e-5f ? horizon : color;
                }

                pixels[j] = new Color(Turn(color.X), Turn(color.Y), Turn(color.Z));
            }

            sides[i] = new ModelImage($"sky {i}", [], pixels, SkySize, SkySize);
        });
        return (sides, Light);

        static float Turn(float value) => MathF.Pow(Math.Clamp(value, 0, 1), 1 / 2.2f);
    }
}
