using Microsoft.Xna.Framework;
using ModelViewer.Loading;
using ModelViewer.Scene;
using Showroom.Loading;

namespace Showroom.Worlds;

/// <summary>
/// Shows the level of the shooter demo of Godot, with its lamps, its robots and its forklifts.
/// </summary>
public static class ReactorWorld
{
    public static World Load(string root)
    {
        var world = new World();
        var folder = Path.Combine(root, "models");
        foreach (var name in new[] { "core", "structure", "props" })
        {
            // flickers with them, because they lie on the crates and the barriers
            world.Props.Add(new Prop(Shapes.RemoveColliders(ModelImporter.Load(Path.Combine(folder, $"{name}.glb"))), Matrix.Identity));
        }

        AddLamps(world, root);
        var level = GodotScene.Read(File.ReadAllText(Path.Combine(root, "level/level.tscn")));
        var robot = ModelImporter.Load(Path.Combine(folder, "red_robot.glb"));
        var spawns = level.Where(node => node.Type == "Marker3D").ToList();
        // starts with the four places of the robots, before the ones of the players
        foreach (var (spawn, i) in spawns.Take(4).Select((spawn, i) => (spawn, i)))
        {
            world.Actors.Add(new Actor(robot, FindClip(robot, i % 3 == 1 ? "Walk-cycle" : "Idle-cycle"), i * 0.7f, _ => spawn.Place));
        }

        var player = ModelImporter.Load(Path.Combine(folder, "player.glb"));
        foreach (var (clip, place) in new[] { ("Idlecombat-cycle", 0), ("Idle-cycle", 1) })
        {
            var spawn = spawns[(spawns.Count - 1 - place + spawns.Count) % spawns.Count].Place;
            world.Actors.Add(new Actor(player, FindClip(player, clip), place, _ => spawn));
        }

        // splits the three forklifts, because the game shows one of them at a time
        var forklift = ModelImporter.Load(Path.Combine(folder, "flying_forklift.glb"));
        for (var i = 0; i < 2; i++)
        {
            var color = new[] { "RedFlyingForklift", "YellowFlyingForklift" }[i];
            var one = new ModelScene(color, forklift.Nodes, [.. forklift.Parts.Where(part => IsUnder(forklift, part.Node, color))], [], []);
            var phase = i * MathF.PI;
            world.Movers.Add(new Mover(one, time => Matrix.CreateTranslation(67.8f, 2.28f + (MathF.Sin(time + phase) * 0.15f), 0) * Matrix.CreateRotationY((-time * MathHelper.TwoPi / 60) + phase)));
        }

        // stands for the light that the game bakes from its many small lamps: warm along the ring, and orange from the core
        for (var i = 0; i < 16; i++)
        {
            var angle = i * MathHelper.TwoPi / 16;
            var (x, z) = (MathF.Cos(angle), MathF.Sin(angle));
            world.Lamps.Add(new Lamp(new Vector3(x * 70, 4, z * 70), new Vector3(3.2f, 2.5f, 1.9f), 34));
            world.Lamps.Add(new Lamp(new Vector3(x * 30, -8, z * 30), new Vector3(5, 1.9f, 0.6f), 45));
        }

        world.WalkSpeed = 12;
        world.Mood = new Mood
        {
            Sun = Vector3.Normalize(new Vector3(0.2f, 1, 0.1f)),
            SunColor = Vector3.Zero,
            ShadowStrength = 0,
            Zenith = new Vector3(0.05f, 0.055f, 0.07f),
            Horizon = new Vector3(0.075f, 0.06f, 0.05f),
            Ground = new Vector3(0.05f, 0.035f, 0.02f),
            Ambient = 3.2f,
            Fog = new Vector3(0.05f, 0.034f, 0.016f),
            FogDensity = 0.006f,
            FogHeight = 0,
            Exposure = 1.5f,
            Glow = 0.08f,
            ShadeRadius = 1.4f,
            Saturation = 1.1f
        };
        return world;
    }

    internal static AnimationClip? FindClip(ModelScene model, string name)
    {
        return model.Clips.FirstOrDefault(clip => clip.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
               ?? model.Clips.FirstOrDefault(clip => clip.Name.Contains(name, StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsUnder(ModelScene model, int node, string name)
    {
        for (; node >= 0; node = model.Nodes[node].Parent)
        {
            if (model.Nodes[node].Name == name)
            {
                return true;
            }
        }

        return false;
    }

    private static void AddLamps(World world, string root)
    {
        // takes the places from the model, and the colors from the scene, where the authors changed them
        var model = ModelImporter.Load(Path.Combine(root, "models/lights.glb"));
        var places = model.ComputeMatrices([.. model.Nodes.Select(node => node.Rest)]);
        var changes = GodotScene.Read(File.ReadAllText(Path.Combine(root, "level/geometry/scenes/lights.tscn")))
            .Where(node => node.Values.ContainsKey("light_color"))
            .ToDictionary(node => Simplify(node.Name), node => node.Values, StringComparer.Ordinal);
        for (var i = 0; i < model.Nodes.Count; i++)
        {
            var name = Simplify(model.Nodes[i].Name);
            // lights the node itself when the file has no separate one for the direction
            if (!changes.TryGetValue(name, out var values) && !changes.TryGetValue($"{name}_Orientation", out values)
                || world.Lamps.Exists(lamp => Vector3.Distance(lamp.Place, places[i].Translation) < 0.01f))
            {
                continue;
            }

            var color = GodotScene.ReadNumbers(values["light_color"]);
            var isSpot = values.ContainsKey("spot_range") || values.ContainsKey("spot_angle");
            var range = values.TryGetValue(isSpot ? "spot_range" : "omni_range", out var text) ? float.Parse(text, System.Globalization.CultureInfo.InvariantCulture) : 25;
            var energy = values.TryGetValue("light_energy", out var strength) ? float.Parse(strength, System.Globalization.CultureInfo.InvariantCulture) : 1;
            var light = new Vector3(MathF.Pow(color[0], 2.2f), MathF.Pow(color[1], 2.2f), MathF.Pow(color[2], 2.2f)) * MathF.Min(energy, 24) * (isSpot ? 0.7f : 1);
            // shines along the back of the node, as every lamp of Godot does
            var direction = isSpot ? Vector3.Normalize(places[i].Forward) : default;
            world.Lamps.Add(new Lamp(places[i].Translation, light, range, direction, isSpot ? 0.78f : -1) { Halo = isSpot ? 0.7f : 2 });
        }

        static string Simplify(string name) => name.Replace('.', '_').Replace(' ', '_');
    }
}
