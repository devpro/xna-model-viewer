using Microsoft.Xna.Framework;
using ModelViewer.Loading;
using ModelViewer.Scene;

namespace Showroom.Worlds;

/// <summary>
/// Shows the towers of a temple in the mountains, when the low sun comes through the haze behind them.
/// </summary>
public static class PagodaWorld
{
    public static World Load(string root)
    {
        var world = new World();
        var materials = new SharedMaterials(world);
        var images = new ImageFiles();
        var model = ModelImporter.Load(Path.Combine(root, "scene.gltf"));
        world.Props.Add(new Prop(Shapes.Dress(model, part => part.Material.Name switch
        {
            "Grass_Diffuse" => materials.Get(part.Material with
            {
                BaseMap = images.GetMasked(Path.Combine(root, "Grass_Diffuse.png"), Path.Combine(root, "GameGrass_Alpha.png")),
                NormalMap = images.Get(Path.Combine(root, "Grass_Normal.png")),
                Color = new Vector3(0.5f, 0.42f, 0.25f),
                Metallic = 0,
                Roughness = 0.95f,
                AlphaMode = AlphaMode.Cutout,
                AlphaCutoff = 0.4f
            }, new Look { Wind = 0.15f }),
            _ => materials.Get(part.Material, Look.Default)
        }), Matrix.Identity));

        // lights the towers from inside, as the author does
        foreach (var place in new Vector3[] { new(-20.24f, 24.93f, -61.49f), new(-2.13f, 42.26f, -159.6f), new(-95.59f, 92.17f, -120.16f) })
        {
            world.Lamps.Add(new Lamp(place, new Vector3(30, 11, 3.5f), 24) { Halo = 1.5f });
        }

        world.WalkSpeed = 16;
        world.Mood = new Mood
        {
            Sun = Vector3.Normalize(new Vector3(0.12f, 0.3f, -1)),
            SunColor = new Vector3(9, 5.6f, 2.6f),
            Zenith = new Vector3(0.12f, 0.13f, 0.18f),
            Horizon = new Vector3(0.85f, 0.58f, 0.3f),
            Ground = new Vector3(0.18f, 0.12f, 0.07f),
            Fog = new Vector3(0.62f, 0.42f, 0.22f),
            FogDensity = 0.0032f,
            FogHeight = 0.012f,
            Ambient = 0.5f,
            Clouds = 0.35f,
            Beams = 0.9f,
            Glow = 0.09f,
            ShadowRange = 320,
            ShadeRadius = 2.5f
        };
        return world;
    }
}
