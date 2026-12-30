using Microsoft.Xna.Framework;
using ModelViewer.Loading;
using ModelViewer.Scene;

namespace Showroom.Worlds;

/// <summary>
/// Shows the brutalist city arena, combat bots and rifle of Liblast.
/// </summary>
public sealed class LiblastWorld
{
    public static World Load(string root)
    {
        var world = new World();
        var cityPath = Path.Combine(root, "maps/city.glb");
        if (File.Exists(cityPath))
        {
            world.Props.Add(new Prop(ModelImporter.Load(cityPath), Matrix.Identity));
        }

        var botPath = Path.Combine(root, "characters/bot01.gltf");
        if (File.Exists(botPath))
        {
            var bot = ModelImporter.Load(botPath);
            var clip = ReactorWorld.FindClip(bot, "idle") ?? bot.Clips.FirstOrDefault();
            foreach (var (x, y, z, yaw) in new[] { (-6f, 0.2f, 4f, 0.6f), (8f, 0.2f, -4f, -1.2f), (0f, 0.2f, -14f, 0.1f) })
            {
                world.Actors.Add(new Actor(bot, clip, x, _ => Matrix.CreateRotationY(yaw) * Matrix.CreateTranslation(x, y, z)));
            }
        }

        var riflePath = Path.Combine(root, "weapons/assault_rifle/assault_rifle.gltf");
        if (File.Exists(riflePath))
        {
            var rifle = ModelImporter.Load(riflePath);
            world.Movers.Add(new Mover(rifle, time => Matrix.CreateScale(3) * Matrix.CreateRotationY(time * 0.9f) * Matrix.CreateTranslation(0, 2.2f + (MathF.Sin(time * 2) * 0.25f), 0)));
            world.Lamps.Add(new Lamp(new Vector3(0, 3.2f, 0), new Vector3(2.5f, 5.5f, 8), 22) { Halo = 1.6f });
        }

        world.WalkSpeed = 16;
        world.Mood = new Mood
        {
            Sun = Vector3.Normalize(new Vector3(0.55f, 0.68f, -0.48f)),
            SunColor = new Vector3(3.6f, 3.2f, 2.7f),
            Zenith = new Vector3(0.1f, 0.24f, 0.56f),
            Horizon = new Vector3(0.56f, 0.66f, 0.78f),
            Ground = new Vector3(0.16f, 0.16f, 0.18f),
            Fog = new Vector3(0.52f, 0.6f, 0.72f),
            FogDensity = 0.0014f,
            FogHeight = 0.015f,
            Clouds = 0.35f,
            Beams = 0.5f,
            ShadowRange = 180,
            Exposure = 0.62f,
            ShadeRadius = 1.4f,
            Ambient = 0.95f
        };
        return world;
    }
}
