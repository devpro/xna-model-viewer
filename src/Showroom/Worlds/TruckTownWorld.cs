using Microsoft.Xna.Framework;
using ModelViewer.Loading;
using ModelViewer.Scene;
using Showroom.Loading;

namespace Showroom.Worlds;

/// <summary>
/// Shows the driving town of the Godot Truck Town demo, with its street lamps, trees and vehicles on the road.
/// </summary>
public sealed class TruckTownWorld
{
    private readonly string _root;
    private readonly World _world = new();

    private TruckTownWorld(string root)
    {
        _root = root;
    }

    public static World Load(string root)
    {
        var builder = new TruckTownWorld(root);
        builder.Build();
        return builder._world;
    }

    private void Build()
    {
        var townPath = Path.Combine(_root, "town/model/town_model.gltf");
        if (File.Exists(townPath))
        {
            var town = ModelImporter.Load(townPath);
            var visible = town.Parts.Where(part => !town.Nodes[part.Node].Name.Contains("Collider", StringComparison.OrdinalIgnoreCase)).ToList();
            _world.Props.Add(new Prop(new ModelScene(town.Name, town.Nodes, visible, town.Clips, town.Warnings), Matrix.Identity));
        }

        var scenePath = Path.Combine(_root, "town/town_scene.tscn");
        var tree = LoadModel("town/tree/scene.gltf", true);
        var lamp = LoadModel("town/lamp/scene.gltf", false);
        if (File.Exists(scenePath))
        {
            foreach (var node in GodotScene.Read(File.ReadAllText(scenePath)))
            {
                if (node.Resource is null)
                {
                    continue;
                }

                if (node.Resource.EndsWith("tree/scene.gltf", StringComparison.OrdinalIgnoreCase) && tree is not null)
                {
                    var height = MathF.Max(1, tree.Bounds.Max.Y - tree.Bounds.Min.Y);
                    var fit = height > 40 ? 20 / height : 1;
                    _world.Props.Add(new Prop(tree, Matrix.CreateScale(fit) * node.Place));
                }
                else if (node.Resource.EndsWith("lamp_scene.tscn", StringComparison.OrdinalIgnoreCase) && lamp is not null)
                {
                    _world.Props.Add(new Prop(lamp, node.Place));
                    _world.Lamps.Add(new Lamp(node.Place.Translation + new Vector3(0, 5.2f, 0), new Vector3(6.5f, 4.2f, 1.8f), 26) { Halo = 1.2f });
                }
            }
        }

        AddVehicles();

        _world.WalkSpeed = 14;
        _world.Mood = new Mood
        {
            Sun = Vector3.Normalize(new Vector3(-0.62f, 0.36f, 0.69f)),
            SunColor = new Vector3(3.8f, 2.5f, 1.5f),
            Zenith = new Vector3(0.11f, 0.22f, 0.52f),
            Horizon = new Vector3(0.76f, 0.52f, 0.38f),
            Ground = new Vector3(0.16f, 0.14f, 0.11f),
            Fog = new Vector3(0.68f, 0.55f, 0.45f),
            FogDensity = 0.0014f,
            FogHeight = 0.015f,
            Clouds = 0.45f,
            Beams = 0.65f,
            ShadowRange = 140,
            Exposure = 0.5f,
            Glow = 0.06f,
            ShadeRadius = 1.2f,
            Ambient = 0.8f
        };
    }

    private void AddVehicles()
    {
        var path = Path.Combine(_root, "vehicles/meshes/meshes.glb");
        if (!File.Exists(path))
        {
            return;
        }

        var all = ModelImporter.Load(path);
        var minivan = Extract(all, "Minivan");
        var tow = Extract(all, "TowTruck");
        var cab = Extract(all, "TruckCab");
        var trailer = Extract(all, "TruckTrailer");

        // places the vehicles along the upper main avenue and town square
        (ModelScene? Model, Vector3 Start, Vector3 End, float Speed, float Phase)[] traffic =
        [
            (minivan, new Vector3(44, 9.2f, 14.3f), new Vector3(12, 9.2f, 14.3f), 0.18f, 0),
            (tow, new Vector3(12, 9.2f, 17.5f), new Vector3(44, 9.2f, 17.5f), 0.14f, 0.4f),
            (cab, new Vector3(42, 11.4f, -6.2f), new Vector3(16, 11.4f, -6.2f), 0.12f, 0.2f),
            (trailer, new Vector3(47.2f, 11.4f, -6.2f), new Vector3(21.2f, 11.4f, -6.2f), 0.12f, 0.2f)
        ];
        foreach (var (model, start, end, speed, phase) in traffic)
        {
            if (model is null)
            {
                continue;
            }

            var direction = Vector3.Normalize(end - start);
            var yaw = MathF.Atan2(direction.X, direction.Z);
            var bottom = model.Bounds.Min.Y;
            _world.Movers.Add(new Mover(model, time =>
            {
                var step = ((time * speed) + phase) % 1;
                var pos = Vector3.Lerp(start, end, step);
                return Matrix.CreateTranslation(0, -bottom, 0) * Matrix.CreateRotationY(yaw) * Matrix.CreateTranslation(pos);
            }));
        }
    }

    private static ModelScene? Extract(ModelScene model, string nodeName)
    {
        var parts = model.Parts.Where(part => IsUnder(model, part.Node, nodeName)).ToList();
        return parts.Count > 0 ? new ModelScene(nodeName, model.Nodes, parts, [], []) : null;
    }

    private static bool IsUnder(ModelScene model, int node, string name)
    {
        for (; node >= 0; node = model.Nodes[node].Parent)
        {
            if (model.Nodes[node].Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private ModelScene? LoadModel(string relative, bool isTree)
    {
        var path = Path.Combine(_root, relative);
        if (!File.Exists(path))
        {
            return null;
        }

        var loaded = ModelImporter.Load(path);
        if (!isTree)
        {
            return loaded;
        }

        return Shapes.Dress(loaded, part =>
        {
            var isLeaf = part.Material.Name.Contains("leav", StringComparison.OrdinalIgnoreCase);
            var material = isLeaf ? part.Material with { AlphaMode = AlphaMode.Cutout, AlphaCutoff = 0.45f, IsSingleSided = false } : part.Material;
            if (isLeaf)
            {
                _world.Looks[material] = new Look { Wind = 0.9f };
            }

            return material;
        });
    }
}
