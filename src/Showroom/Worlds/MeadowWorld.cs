using Microsoft.Xna.Framework;
using ModelViewer.Loading;
using ModelViewer.Scene;
using Showroom.Loading;

namespace Showroom.Worlds;

/// <summary>
/// Shows the meadow of GDQuest, with its robots. The game paints it with shaders of its own, so the surfaces are made again here from the same images.
/// </summary>
public sealed class MeadowWorld
{
    private const float ImageSize = 3.3f;
    private const float FlatGround = 0.72f;

    private readonly string _root;
    private readonly ImageFiles _images = new();
    private readonly World _world = new();

    private MeadowWorld(string root)
    {
        _root = root;
    }

    public static World Load(string root)
    {
        var builder = new MeadowWorld(root);
        builder.Build();
        return builder._world;
    }

    private void Build()
    {
        var scene = GodotScene.Read(File.ReadAllText(Path.Combine(_root, "main.tscn")));
        var bark = GetMaterial("bark", "level/trees/simple_bark/simple_bark");
        var leaves = GetMaterial("pine leaves", "level/trees/simple_pine_leaves/simple_pin_leaves", 1);
        var bushes = GetMaterial("bush leaves", "level/bushes/simple_leaves/simple_leaves", 0.8f);
        var trunk = GetMaterial("trunk", "level/dark_bark/dark_bark");
        var flower = GetMaterial("flower", "level/flowers/textures/flower_head", 0.8f);
        var blade = new ModelMaterial("grass") { Roughness = 0.8f };
        _world.Looks[blade] = new Look { Wind = 1.6f, HasShadow = false };

        var terrain = ModelImporter.Load(Path.Combine(_root, "level/terrain.glb"));
        _world.Props.Add(new Prop(Paint(terrain, trunk), Matrix.Identity));

        var tree = Shapes.Dress(ModelImporter.Load(Path.Combine(_root, "level/trees/tree.obj")), part => IsFirst(part) ? leaves : bark);
        var bush = Shapes.Dress(ModelImporter.Load(Path.Combine(_root, "level/bushes/bush.obj")), _ => bushes);
        var flowers = Shapes.Dress(ModelImporter.Load(Path.Combine(_root, "level/flowers/flower_patch.obj")), _ => flower);
        var grass = ColorGrass(ModelImporter.Load(Path.Combine(_root, "level/grass/grass_1_geo.obj")), blade);
        var models = new Dictionary<string, ModelScene>
        {
            ["level/trees/tree.tscn"] = tree,
            ["level/bushes/bush.tscn"] = bush,
            ["level/flowers/flower_patch.tscn"] = flowers,
            ["level/grass/grass_chunk.tscn"] = grass,
            ["level/mushroom/jumping_pad.tscn"] = ModelImporter.Load(Path.Combine(_root, "level/mushroom/mushroom.glb")),
            ["level/box/box.tscn"] = ModelImporter.Load(Path.Combine(_root, "level/box/box_visuals/box.glb"))
        };
        foreach (var node in scene.Where(node => node.Resource is not null))
        {
            if (models.TryGetValue(node.Resource!, out var model))
            {
                _world.Props.Add(new Prop(model, node.Place));
            }
        }

        AddRobots(scene);
        var water = new ModelMaterial("water") { Color = new Vector3(0.02f, 0.16f, 0.3f), Opacity = 0.75f, AlphaMode = AlphaMode.Blend };
        _world.Looks[water] = new Look { IsWater = true, HasShadow = false };
        _world.Props.Add(new Prop(Shapes.Ground("water", new Vector2(-13, 8), 600, 8, 10, (_, _) => -2, (_, _) => Color.White, water), Matrix.Identity));

        _world.WalkSpeed = 7;
        _world.Mood = new Mood
        {
            Sun = Vector3.Normalize(new Vector3(0.45f, 0.62f, -0.45f)),
            SunColor = new Vector3(3.4f, 3, 2.5f),
            Zenith = new Vector3(0.1f, 0.3f, 0.75f),
            Horizon = new Vector3(0.5f, 0.72f, 0.95f),
            Ground = new Vector3(0.13f, 0.16f, 0.08f),
            Fog = new Vector3(0.5f, 0.68f, 0.9f),
            FogDensity = 0.0025f,
            Clouds = 0.5f,
            Beams = 0.5f,
            ShadowRange = 110,
            Exposure = 0.72f,
            ShadeRadius = 0.7f
        };
    }

    private static bool IsFirst(ModelPart part)
    {
        // tells the leaves by their shape, because the file does not name them: they start far above the ground
        return part.Vertices.Average(vertex => vertex.Position.Y) > 1.6f || part.Material.Name.Contains("lea", StringComparison.OrdinalIgnoreCase);
    }

    private ModelMaterial GetMaterial(string name, string path, float wind = 0)
    {
        ModelImage? Get(string end) => _images.Get(Path.Combine(_root, $"{path}_{end}.png"));
        var orm = Get("orm");
        var material = new ModelMaterial(name)
        {
            BaseMap = Get("albedo"),
            NormalMap = Get("normal"),
            RoughMap = orm,
            OcclusionMap = orm,
            Roughness = 1,
            AlphaMode = wind > 0 ? AlphaMode.Cutout : AlphaMode.Opaque
        };
        _world.Looks[material] = new Look { Wind = wind };
        return material;
    }

    /// <summary>
    /// Gives grass to what is flat and rock to what is steep, as the shader of the game does.
    /// </summary>
    private ModelScene Paint(ModelScene terrain, ModelMaterial trunk)
    {
        var grass = GetMaterial("terrain grass", "level/terrain/textures/grass_mat");
        var cliff = GetMaterial("terrain cliff", "level/terrain/textures/cliff_mat");
        var parts = new List<ModelPart>();
        foreach (var part in terrain.Parts)
        {
            var isTrunk = terrain.Nodes[part.Node].Name.Contains("trunk", StringComparison.OrdinalIgnoreCase);
            var (flat, steep) = (new List<ModelVertex>(), new List<ModelVertex>());
            for (var i = 0; i + 2 < part.Indices.Length; i += 3)
            {
                var corners = new[] { part.Vertices[part.Indices[i]], part.Vertices[part.Indices[i + 1]], part.Vertices[part.Indices[i + 2]] };
                var face = Vector3.Cross(corners[1].Position - corners[0].Position, corners[2].Position - corners[0].Position);
                face = face.LengthSquared() > 0 ? Vector3.Normalize(face) : Vector3.Up;
                var isFlat = MathF.Abs(face.Y) > FlatGround;
                foreach (var corner in corners)
                {
                    var p = corner.Position;
                    var place = isFlat ? new Vector2(p.X, p.Z) : MathF.Abs(face.X) > MathF.Abs(face.Z) ? new Vector2(p.Z, -p.Y) : new Vector2(p.X, -p.Y);
                    // changes the green a little from place to place, which hides that the image repeats
                    var tone = isFlat ? 0.78f + (0.22f * Shapes.Noise(p.X * 0.12f, p.Z * 0.12f)) : 1;
                    (isFlat ? flat : steep).Add(corner with { TextureCoordinate = isTrunk ? corner.TextureCoordinate : place / ImageSize, Color = new Color(tone, tone, tone) });
                }
            }

            Add(flat, isTrunk ? trunk : grass);
            Add(steep, isTrunk ? trunk : cliff);

            void Add(List<ModelVertex> vertices, ModelMaterial material)
            {
                if (vertices.Count > 0)
                {
                    parts.Add(part with { Vertices = [.. vertices], Indices = [.. Enumerable.Range(0, vertices.Count)], Material = material });
                }
            }
        }

        return new ModelScene(terrain.Name, terrain.Nodes, parts, [], []);
    }

    private static ModelScene ColorGrass(ModelScene model, ModelMaterial material)
    {
        // goes from a dark root to a light top, and points up as the ground does, so that the blades blend in it
        return new ModelScene(model.Name, model.Nodes,
        [
            .. model.Parts.Select(part => part with
            {
                Material = material,
                Vertices = [.. part.Vertices.Select(vertex => vertex with { Normal = Vector3.Up, Color = new Color(Vector3.Lerp(new Vector3(0.36f, 0.62f, 0.2f), new Vector3(0.12f, 0.34f, 0.14f), MathHelper.Clamp(vertex.TextureCoordinate.Y, 0, 1))) })]
            })
        ], [], []);
    }

    private void AddRobots(List<GodotNode> scene)
    {
        var hero = ModelImporter.Load(Path.Combine(_root, "player/gdbot/model/gdbot.glb"));
        var bee = ModelImporter.Load(Path.Combine(_root, "enemies/bee_bot/bee_bot.glb"));
        var beetle = ModelImporter.Load(Path.Combine(_root, "enemies/beetle_bot/beetle_bot_fused.glb"));
        var random = new Random(3);
        foreach (var node in scene)
        {
            var phase = (float)random.NextDouble() * 6;
            if (node.Name == "Player")
            {
                _world.Actors.Add(new Actor(hero, ReactorWorld.FindClip(hero, "idle"), 0, _ => Matrix.CreateRotationY(0.6f) * node.Place));
                _world.Actors.Add(new Actor(hero, ReactorWorld.FindClip(hero, "run"), 0, time => GetWalk(time * 0.75f, 5.5f) * node.Place));
            }
            else if (node.Resource?.EndsWith("bee_bot.tscn", StringComparison.Ordinal) == true)
            {
                _world.Actors.Add(new Actor(bee, ReactorWorld.FindClip(bee, "idle"), phase, time => Matrix.CreateTranslation(0, 1.6f + (MathF.Sin(time + phase) * 0.25f), 0) * node.Place));
            }
            else if (node.Resource?.EndsWith("beetle_bot.tscn", StringComparison.Ordinal) == true)
            {
                _world.Actors.Add(new Actor(beetle, ReactorWorld.FindClip(beetle, "walk"), phase, time => GetWalk((time * 0.4f) + phase, 1.6f) * node.Place));
            }
        }
    }

    /// <summary>
    /// Walks around a circle, with the face forward.
    /// </summary>
    internal static Matrix GetWalk(float angle, float radius)
    {
        return Matrix.CreateTranslation(radius, 0, 0) * Matrix.CreateRotationY(-angle);
    }
}
