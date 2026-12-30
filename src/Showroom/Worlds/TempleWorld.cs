using Microsoft.Xna.Framework;
using ModelViewer.Loading;
using ModelViewer.Scene;

namespace Showroom.Worlds;

/// <summary>
/// Shows the temple that Epic Games made to test the light of its engine, with the camera path of the file.
/// </summary>
public static class TempleWorld
{
    public static World Load(string root)
    {
        var world = new World();
        var materials = new SharedMaterials(world);
        var model = OpenContent.Dress(ModelImporter.Load(Path.Combine(root, "SunTemple_v4", "SunTemple", "SunTemple.fbx")), material => Tune(material, materials));
        world.Props.Add(new Prop(model, Matrix.Identity));

        var nodes = model.Animate(null, 0);
        var fires = model.Lamps.Where(lamp => !lamp.IsSun).Select(lamp => nodes[lamp.Node].Translation).ToList();
        world.GetLamps = time => [.. fires.Select((fire, i) => new Lamp(fire, new Vector3(1, 0.4f, 0.12f) * 1.5f * CampfireWorld.Flicker(time + (i * 7)), 11) { Halo = 0.6f })];
        world.Lamps.AddRange(world.GetLamps(0));
        // borrows the flames of another pack, because the file only has the embers
        var flames = Path.Combine(root, "..", CampfireWorld.FireFile);
        if (File.Exists(flames))
        {
            CampfireWorld.AddFires(world, flames, fires.Select(fire => fire - new Vector3(0, 0.22f, 0)), 0.42f);
        }

        var sun = model.Lamps.First(lamp => lamp.IsSun);
        // plays the path in three views, because it lasts almost as long as three of them
        world.Shots.AddRange(Enumerable.Repeat(OpenContent.Film(model, "Camera"), 3));
        world.IsFilm = true;
        world.WalkSpeed = 6;
        world.Mood = new Mood
        {
            Sun = -Vector3.Normalize(Vector3.TransformNormal(sun.Direction, nodes[sun.Node])),
            SunColor = new Vector3(3.4f, 2.1f, 1.15f),
            Zenith = new Vector3(0.12f, 0.24f, 0.5f),
            Horizon = new Vector3(0.5f, 0.48f, 0.5f),
            Ground = new Vector3(0.22f, 0.17f, 0.13f),
            Fog = new Vector3(0.45f, 0.42f, 0.42f),
            FogDensity = 0.0015f,
            Ambient = 0.2f,
            Beams = 0.4f,
            Clouds = 0.5f,
            ShadowRange = 120,
            ShadeRadius = 0.8f
        };
        return world;
    }

    private static ModelMaterial Tune(ModelMaterial material, SharedMaterials materials)
    {
        var isPlant = material.Name.Contains("Tree_Branches", StringComparison.Ordinal) || material.Name.StartsWith("Soul_Tree", StringComparison.Ordinal);
        if (isPlant)
        {
            // leaves out the glow of the leaves, which stands for the sun behind them
            return materials.Get(material with { Emissive = Vector3.Zero, EmissiveMap = null, AlphaMode = AlphaMode.Cutout, AlphaCutoff = 0.35f }, new Look { Wind = 0.4f });
        }

        return materials.Get(material.EmissiveMap is null ? material : material with { Emissive = new Vector3(5) }, Look.Default);
    }
}
