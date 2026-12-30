using System.Text.Json;
using Microsoft.Xna.Framework;
using ModelViewer.Loading;
using ModelViewer.Scene;
using Showroom.Loading;

namespace Showroom.Worlds;

/// <summary>
/// Puts the winter forest of Dogwalk together from its glTF asset index, with Pinda, Chocomel and the birds.
/// </summary>
public sealed class DogwalkWorld
{
    private readonly string _root;
    private readonly World _world = new();
    private readonly SharedMaterials _materials;
    private readonly Dictionary<string, string> _assets = [];
    private readonly Dictionary<string, ModelScene?> _models = [];
    private readonly Dictionary<string, JsonDocument?> _documents = [];

    private DogwalkWorld(string root)
    {
        _root = root;
        _materials = new SharedMaterials(_world);
    }

    public static World Load(string root)
    {
        var builder = new DogwalkWorld(root);
        builder.Build();
        return builder._world;
    }

    /// <summary>
    /// Reads the local transform of a glTF node, either as a matrix or as scale, rotation and translation.
    /// </summary>
    public static Matrix ReadNodeTransform(JsonElement node)
    {
        if (node.TryGetProperty("matrix", out var matrix) && matrix.GetArrayLength() == 16)
        {
            float[] m = [.. matrix.EnumerateArray().Select(item => item.GetSingle())];
            return new Matrix(m[0], m[1], m[2], m[3], m[4], m[5], m[6], m[7], m[8], m[9], m[10], m[11], m[12], m[13], m[14], m[15]);
        }

        var scale = Vector3.One;
        if (node.TryGetProperty("scale", out var s) && s.GetArrayLength() == 3)
        {
            scale = new Vector3(s[0].GetSingle(), s[1].GetSingle(), s[2].GetSingle());
        }

        var rotation = Quaternion.Identity;
        if (node.TryGetProperty("rotation", out var r) && r.GetArrayLength() == 4)
        {
            rotation = new Quaternion(r[0].GetSingle(), r[1].GetSingle(), r[2].GetSingle(), r[3].GetSingle());
        }

        var translation = Vector3.Zero;
        if (node.TryGetProperty("translation", out var t) && t.GetArrayLength() == 3)
        {
            translation = new Vector3(t[0].GetSingle(), t[1].GetSingle(), t[2].GetSingle());
        }

        return Matrix.CreateScale(scale) * Matrix.CreateFromQuaternion(rotation) * Matrix.CreateTranslation(translation);
    }

    private void Build()
    {
        LoadAssetIndex();
        WalkAsset("assets/sets/world/SE-world.gltf", Matrix.Identity, 0);
        AddSceneEntities();
        AddCharacters();
        DisposeDocuments();

        // puts a warm glow in the fireplace next to the camping table
        _world.Lamps.Add(new Lamp(new Vector3(8.2f, 0.8f, 3.3f), new Vector3(8, 3.4f, 1.1f), 16) { Halo = 1.4f });
        _world.WalkSpeed = 10;
        _world.Mood = new Mood
        {
            Sun = Vector3.Normalize(new Vector3(0.55f, 0.52f, -0.65f)),
            SunColor = new Vector3(3.4f, 2.9f, 2.4f),
            Zenith = new Vector3(0.14f, 0.24f, 0.72f),
            Horizon = new Vector3(0.38f, 0.68f, 0.96f),
            Ground = new Vector3(0.45f, 0.5f, 0.58f),
            Fog = new Vector3(0.65f, 0.76f, 0.88f),
            FogDensity = 0.0022f,
            FogHeight = 0.03f,
            Clouds = 0.45f,
            Beams = 0.5f,
            ShadowRange = 120,
            Exposure = 0.58f,
            ShadeRadius = 1.1f,
            Ambient = 0.9f
        };
    }

    private void LoadAssetIndex()
    {
        var path = Path.Combine(_root, "asset_index.json");
        if (!File.Exists(path))
        {
            return;
        }

        using var document = JsonDocument.Parse(File.ReadAllText(path));
        if (!document.RootElement.TryGetProperty("assets", out var assets))
        {
            return;
        }

        foreach (var entry in assets.EnumerateObject())
        {
            if (entry.Value.TryGetProperty("filepath", out var file) && file.GetString() is { } relative)
            {
                _assets[entry.Name] = relative;
            }
        }
    }

    private void WalkAsset(string relative, Matrix world, int depth)
    {
        if (depth > 8 || ShouldSkip(relative) || GetDocument(relative) is not { } document)
        {
            return;
        }

        var root = document.RootElement;
        if (root.TryGetProperty("meshes", out var meshes) && meshes.GetArrayLength() > 0 && GetModel(relative) is { } model)
        {
            _world.Props.Add(new Prop(model, world));
        }

        if (!root.TryGetProperty("nodes", out var nodes) || nodes.GetArrayLength() == 0)
        {
            return;
        }

        var nodeList = nodes.EnumerateArray().ToArray();
        var roots = GetRootNodes(root, nodeList.Length);
        foreach (var index in roots)
        {
            WalkNode(nodeList, index, world, depth);
        }
    }

    private void WalkNode(JsonElement[] nodes, int index, Matrix parent, int depth)
    {
        if (index < 0 || index >= nodes.Length)
        {
            return;
        }

        var node = nodes[index];
        var name = node.TryGetProperty("name", out var text) ? text.GetString() ?? "" : "";
        if (ShouldSkip(name))
        {
            return;
        }

        var place = ReadNodeTransform(node) * parent;
        if (node.TryGetProperty("extras", out var extras)
            && extras.TryGetProperty("instance_asset_id", out var id)
            && id.GetString() is { } key
            && _assets.TryGetValue(key, out var target))
        {
            WalkAsset(target, place, depth + 1);
        }

        if (node.TryGetProperty("children", out var children))
        {
            foreach (var child in children.EnumerateArray())
            {
                WalkNode(nodes, child.GetInt32(), place, depth);
            }
        }
    }

    private static IEnumerable<int> GetRootNodes(JsonElement root, int count)
    {
        if (root.TryGetProperty("scenes", out var scenes) && scenes.GetArrayLength() > 0)
        {
            var sceneIndex = root.TryGetProperty("scene", out var active) ? active.GetInt32() : 0;
            if (sceneIndex >= 0 && sceneIndex < scenes.GetArrayLength() && scenes[sceneIndex].TryGetProperty("nodes", out var list))
            {
                return [.. list.EnumerateArray().Select(item => item.GetInt32())];
            }
        }

        return Enumerable.Range(0, count);
    }

    private static bool ShouldSkip(string name)
    {
        return name.Contains("utility", StringComparison.OrdinalIgnoreCase)
               || name.Contains("detection", StringComparison.OrdinalIgnoreCase)
               || name.Contains("collision", StringComparison.OrdinalIgnoreCase)
               || name.Contains("tripping", StringComparison.OrdinalIgnoreCase)
               || name.Contains("pine_tree_alpha", StringComparison.OrdinalIgnoreCase)
               || name.Contains("logo", StringComparison.OrdinalIgnoreCase)
               || name.Contains("emote", StringComparison.OrdinalIgnoreCase)
               || name.Contains("camera", StringComparison.OrdinalIgnoreCase);
    }

    private void AddSceneEntities()
    {
        var path = Path.Combine(_root, "source/levels/world.tscn");
        if (!File.Exists(path))
        {
            return;
        }

        var resources = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["assets/char/birds/bird_01.tscn"] = "assets/char/birds/bird_01.gltf",
            ["assets/char/birds/bird_02.tscn"] = "assets/char/birds/bird_02.gltf",
            ["assets/char/birds/bird_03.tscn"] = "assets/char/birds/bird_03.gltf",
            ["assets/props/branch/PR-branch.tscn"] = "assets/props/branch/PR-branch.gltf",
            ["assets/props/tennis_ball/PR-tennis_ball.tscn"] = "assets/props/tennis_ball/PR-tennis_ball.gltf",
            ["assets/props/traffic_cone/PR-traffic_cone.tscn"] = "assets/props/traffic_cone/PR-traffic_cone.gltf",
            ["assets/props/shovel/PR-shovel.tscn"] = "assets/props/shovel/PR-shovel.gltf"
        };
        foreach (var node in GodotScene.Read(File.ReadAllText(path)))
        {
            if (node.Resource is null)
            {
                continue;
            }

            if (resources.TryGetValue(node.Resource, out var gltf) && GetModel(gltf) is { } model)
            {
                _world.Props.Add(new Prop(model, node.Place));
            }
            else if (node.Resource.EndsWith("carp.tscn", StringComparison.OrdinalIgnoreCase) && GetModel("assets/char/fish/fish.gltf") is { } fish)
            {
                var phase = node.Place.Translation.X * 0.2f;
                _world.Movers.Add(new Mover(fish, time => MeadowWorld.GetWalk((time * 0.45f) + phase, 2.2f) * node.Place));
            }
        }
    }

    private void AddCharacters()
    {
        if (GetModel("assets/char/pinda/Pinda.gltf") is { } pinda)
        {
            var idle = LoadClip(pinda, "animations/world/LOOP-pinda-idle_happy/LOOP-pinda-idle_happy.gltf");
            _world.Actors.Add(new Actor(pinda, idle, 0, _ => Matrix.CreateRotationY(0.55f) * Matrix.CreateTranslation(-1.8f, 0, 2.4f)));
            var walk = LoadClip(pinda, "animations/world/LOOP-pinda-walk/LOOP-pinda-walk.gltf");
            _world.Actors.Add(new Actor(pinda, walk, 0, time => MeadowWorld.GetWalk(time * 0.22f, 5.2f) * Matrix.CreateTranslation(18, 0.1f, 34)));
        }

        if (GetModel("assets/char/chocomel/Chocomel.gltf") is { } chocomel)
        {
            var idle = LoadClip(chocomel, "animations/world/LOOP-chocomel-idle/LOOP-chocomel-idle.gltf");
            _world.Actors.Add(new Actor(chocomel, idle, 0.4f, _ => Matrix.CreateRotationY(-0.6f) * Matrix.CreateTranslation(-0.3f, 0, 3.2f)));
            var run = LoadClip(chocomel, "animations/world/LOOP-chocomel-run/LOOP-chocomel-run.gltf");
            _world.Actors.Add(new Actor(chocomel, run, 0.2f, time => MeadowWorld.GetWalk((time * 0.22f) + 0.35f, 5.8f) * Matrix.CreateTranslation(18, 0.1f, 34)));
        }
    }

    private AnimationClip? LoadClip(ModelScene model, string relative)
    {
        var path = Path.Combine(_root, relative);
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            var moves = MoveSet.From(ModelImporter.Load(path));
            return moves.Clips.Count > 0 ? MoveTransfer.TryCreate(moves, model)?.Convert(moves.Clips[0]) : null;
        }
        catch (ModelLoadException)
        {
            return null;
        }
    }

    private JsonDocument? GetDocument(string relative)
    {
        if (!_documents.TryGetValue(relative, out var document))
        {
            var path = Path.Combine(_root, relative);
            document = File.Exists(path) ? JsonDocument.Parse(File.ReadAllText(path)) : null;
            _documents[relative] = document;
        }

        return document;
    }

    private void DisposeDocuments()
    {
        foreach (var document in _documents.Values)
        {
            document?.Dispose();
        }

        _documents.Clear();
    }

    private ModelScene? GetModel(string relative)
    {
        if (!_models.TryGetValue(relative, out var model))
        {
            var path = Path.Combine(_root, relative);
            model = File.Exists(path) ? TryLoad(path, relative) : null;
            _models[relative] = model;
        }

        return model;
    }

    private ModelScene? TryLoad(string path, string relative)
    {
        try
        {
            var loaded = ModelImporter.Load(path);
            // removes Blender collision, helper and dummy mask meshes, and clears vertex colors that hold shader masks for snow and wind
            var visible = loaded.Parts.Where(part => !IsHelper(loaded, part.Node) && !part.Material.Name.StartsWith("DUMMY-", StringComparison.OrdinalIgnoreCase)).Select(part => part with
            {
                Material = TuneMaterial(part.Material, relative),
                Vertices = [.. part.Vertices.Select(vertex => vertex with { Color = Color.White })]
            }).ToList();
            return visible.Count > 0 ? new ModelScene(loaded.Name, loaded.Nodes, visible, loaded.Clips, loaded.Warnings) : null;
        }
        catch (ModelLoadException exception)
        {
            Console.Error.WriteLine(exception.Message);
            return null;
        }
    }

    private static bool IsHelper(ModelScene model, int node)
    {
        for (; node >= 0; node = model.Nodes[node].Parent)
        {
            var name = model.Nodes[node].Name;
            if (name.StartsWith("COL-", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("HLP-", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("TRIG-", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("ZONE-", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("CAM-", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    // restores opaque surfaces and clears the white emissive factor that the Blender Studio shader exports on every material
    private ModelMaterial TuneMaterial(ModelMaterial material, string relative)
    {
        var name = material.Name;
        var isWater = name.Contains("water_surface", StringComparison.OrdinalIgnoreCase);
        var isSoftBlend = isWater
            || name.Contains("ice_floes", StringComparison.OrdinalIgnoreCase)
            || name.Contains("crack", StringComparison.OrdinalIgnoreCase)
            || name.Contains("bubble", StringComparison.OrdinalIgnoreCase)
            || name.Contains("transition", StringComparison.OrdinalIgnoreCase)
            || name.Contains("mouth", StringComparison.OrdinalIgnoreCase)
            || name.Contains("tear", StringComparison.OrdinalIgnoreCase);
        var isCutout = !isSoftBlend && (
            name.Contains("leave", StringComparison.OrdinalIgnoreCase)
            || name.Contains("foliage", StringComparison.OrdinalIgnoreCase)
            || name.Contains("bush", StringComparison.OrdinalIgnoreCase)
            || name.Contains("reed", StringComparison.OrdinalIgnoreCase)
            || name.Contains("grass", StringComparison.OrdinalIgnoreCase)
            || name.Contains("pine_cut", StringComparison.OrdinalIgnoreCase)
            || name.Contains("knothole", StringComparison.OrdinalIgnoreCase)
            || name.Contains("willow", StringComparison.OrdinalIgnoreCase)
            || name.Contains("edge", StringComparison.OrdinalIgnoreCase)
            || name.Contains("snow_patch", StringComparison.OrdinalIgnoreCase)
            || relative.Contains("shrubs_and_grass", StringComparison.OrdinalIgnoreCase)
            || relative.Contains("pine_tree_alpha", StringComparison.OrdinalIgnoreCase)
            || relative.Contains("pine_cuts", StringComparison.OrdinalIgnoreCase)
            || relative.Contains("pines_knotholes", StringComparison.OrdinalIgnoreCase));

        var mode = isSoftBlend ? AlphaMode.Blend : isCutout ? AlphaMode.Cutout : AlphaMode.Opaque;
        var isPlant = isCutout && !name.Contains("edge", StringComparison.OrdinalIgnoreCase) && !name.Contains("snow_patch", StringComparison.OrdinalIgnoreCase)
            && !relative.Contains("cuts", StringComparison.OrdinalIgnoreCase) && !relative.Contains("knothole", StringComparison.OrdinalIgnoreCase);
        var tuned = material with
        {
            Emissive = Vector3.Zero,
            EmissiveMap = null,
            Opacity = isWater ? 0.78f : material.Opacity,
            Roughness = isWater ? 0.12f : MathF.Max(material.Roughness, 0.55f),
            AlphaMode = mode,
            AlphaCutoff = name.Contains("edge", StringComparison.OrdinalIgnoreCase) || name.Contains("snow_patch", StringComparison.OrdinalIgnoreCase) ? 0.25f : 0.45f,
            IsSingleSided = !isCutout && !isSoftBlend && material.IsSingleSided
        };
        return _materials.Get(tuned, new Look
        {
            IsWater = isWater,
            Wind = isPlant ? 0.65f : 0,
            HasShadow = !isSoftBlend && !name.Contains("edge", StringComparison.OrdinalIgnoreCase) && !name.Contains("snow_patch", StringComparison.OrdinalIgnoreCase)
        });
    }
}
