using Microsoft.Xna.Framework;
using ModelViewer.Loading;
using ModelViewer.Scene;

namespace Showroom.Worlds;

/// <summary>
/// Shows the camp that AMD lights with one fire, under the Milky Way.
/// </summary>
public static class CampfireWorld
{
    // is the number of pictures of the fire on each side of its image
    private const int FirePictures = 12;

    private static readonly Vector3 s_fire = new(-47.35f, -27.05f, -40.45f);

    public static World Load(string root)
    {
        var world = new World();
        var materials = new SharedMaterials(world);
        var model = ModelImporter.Load(Path.Combine(root, "Campfire", "Campfire_scene_groundscaled.gltf"));
        world.Props.Add(new Prop(Shapes.Dress(model, part => Tune(part.Material, materials)), Matrix.Identity));
        AddFire(world, Path.Combine(root, "FlipBookAnimationTextures", "cf_loop_comp_v1_mosaic.png"));
        world.GetLamps = time => [new Lamp(s_fire + new Vector3(0, 0.75f, 0), new Vector3(1, 0.42f, 0.13f) * 2.6f * Flicker(time), 26) { Halo = 0.7f }];
        world.Lamps.AddRange(world.GetLamps(0));
        world.WalkSpeed = 4;
        world.Mood = new Mood
        {
            // is the moon
            Sun = Vector3.Normalize(new Vector3(-0.4f, 0.6f, -0.5f)),
            SunColor = new Vector3(0.16f, 0.22f, 0.38f),
            Zenith = new Vector3(0.012f, 0.02f, 0.045f),
            Horizon = new Vector3(0.02f, 0.03f, 0.055f),
            Ground = new Vector3(0.012f, 0.012f, 0.016f),
            Fog = Vector3.Zero,
            FogDensity = 0,
            Exposure = 1.2f,
            Glow = 0.08f,
            // sees as far as the ball of stars around the camp
            ShadowRange = 140
        };
        return world;
    }

    /// <summary>
    /// Gives how strong the fire is at a time, around one. Three waves that never meet again look like chance.
    /// </summary>
    public static float Flicker(float time)
    {
        return 1 + (0.07f * MathF.Sin(time * 9.1f)) + (0.05f * MathF.Sin(time * 15.7f)) + (0.04f * MathF.Sin(time * 23.3f));
    }

    // crosses three pictures of the fire, so that it has the same body from every side
    private static void AddFire(World world, string file)
    {
        var material = new ModelMaterial("fire") { Color = Vector3.Zero, IsUnlit = true, Emissive = new Vector3(1.1f), EmissiveMap = new ModelImage(file, File.ReadAllBytes(file)), AlphaMode = AlphaMode.Blend };
        world.Looks[material] = new Look { IsAdditive = true, HasShadow = false, Pictures = FirePictures, PictureRate = 30 };
        const float size = 0.75f;
        ModelVertex[] vertices =
        [
            new(new Vector3(-size, 0, 0), Vector3.Up, Color.White, new Vector2(0, 1)), new(new Vector3(size, 0, 0), Vector3.Up, Color.White, new Vector2(1, 1)),
            new(new Vector3(size, size * 2, 0), Vector3.Up, Color.White, new Vector2(1, 0)), new(new Vector3(-size, size * 2, 0), Vector3.Up, Color.White, new Vector2(0, 0))
        ];
        var flame = Shapes.Single("fire", vertices, [0, 1, 2, 0, 2, 3], material);
        world.Props.AddRange(Enumerable.Range(0, 3).Select(i => new Prop(flame, Matrix.CreateRotationY(MathHelper.Pi * i / 3) * Matrix.CreateTranslation(s_fire))));
    }

    private static ModelMaterial Tune(ModelMaterial material, SharedMaterials materials)
    {
        return material.Name switch
        {
            "Stars" => materials.Get(material with { Color = Vector3.Zero, Emissive = new Vector3(14), IsUnlit = true }, new Look { HasShadow = false }),
            "Vegetation_cheap" or "Tree_cheap_master" => materials.Get(material with { Roughness = 1 }, new Look { Wind = 0.3f }),
            // has no roughness in the file, which would make mirrors of the rocks
            _ => materials.Get(material with { Roughness = material.RoughMap is null ? 0.9f : 1 }, Look.Default)
        };
    }
}
