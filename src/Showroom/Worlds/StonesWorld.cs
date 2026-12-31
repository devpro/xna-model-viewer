using Microsoft.Xna.Framework;

namespace Showroom.Worlds;

/// <summary>
/// Builds a village of the Celts in the mist of the morning: round houses near a lake, and a circle of old stones on the hill.
/// </summary>
public sealed class StonesWorld : AncientBuilder
{
    private static readonly Vector2 s_lake = new(72, 44);
    private static readonly Vector2 s_hill = new(-6, -128);
    private readonly List<Vector2> _fires = [new(-22, 22), new(-58, 52), new(20, -14), new(-6, -128)];

    private StonesWorld(string root)
        : base(root, new Vector3(0.1f, 0.24f, 0.14f))
    {
    }

    public static World Load(string root)
    {
        var builder = new StonesWorld(root);
        builder.Build();
        return builder.World;
    }

    private void Build()
    {
        World.Props.Add(new Prop(Shapes.Ground("meadow", new Vector2(0, -30), 1100, 440, 12, GetHeight, GetTone, GetGround("temperate/grass_04", 0.95f)), Matrix.Identity));
        Lay("temperate/mud_01", new Vector2(-10, -20), 270, 270, 8, IsPath, 0.7f);
        AddSea(s_lake, 190, 0, new Vector3(0.03f, 0.06f, 0.055f));
        AddVillage();
        AddPlants();
        AddPeople();
        foreach (var fire in _fires)
        {
            var height = GetHeight(fire.X, fire.Y);
            Place("props/special/eyecandy/campfire.xml", fire.X, fire.Y, 0);
            World.Lamps.Add(new Lamp(new Vector3(fire.X, height + 1.4f, fire.Y), new Vector3(9, 3.4f, 0.8f), 26) { Halo = 1.6f });
        }

        World.WalkSpeed = 12;
        World.Mood = new Mood
        {
            Sun = Vector3.Normalize(new Vector3(0.62f, 0.2f, -0.75f)),
            SunColor = new Vector3(5.4f, 3.3f, 1.7f),
            Zenith = new Vector3(0.14f, 0.24f, 0.4f),
            Horizon = new Vector3(0.8f, 0.6f, 0.42f),
            Ground = new Vector3(0.1f, 0.13f, 0.08f),
            Fog = new Vector3(0.5f, 0.47f, 0.42f),
            FogDensity = 0.0042f,
            FogHeight = 0.05f,
            Clouds = 0.35f,
            Beams = 1,
            ShadowRange = 230,
            Exposure = 0.5f,
            ShadeRadius = 1.5f,
            Ambient = 0.8f,
            Saturation = 1.2f
        };
    }

    // digs the lake, and raises the round hill of the stones
    protected override float GetHeight(float x, float z)
    {
        var place = new Vector2(x, z);
        var edge = Vector2.Distance(place, s_lake) + ((Shapes.Noise(x * 0.04f, z * 0.04f) - 0.5f) * 22);
        var lake = MathHelper.SmoothStep(-5.5f, 1.8f, (edge - 42) / 18);
        var hill = MathHelper.SmoothStep(0, 15, (96 - Vector2.Distance(place, s_hill)) / 62);
        var far = MathF.Max(0, Vector2.Distance(place, new Vector2(0, -30)) - 170);
        var rough = (Shapes.Noise(x * 0.03f, z * 0.03f) - 0.5f) * 2 * Math.Clamp((edge - 60) / 20, 0, 1);
        return lake + hill + rough + (MathF.Min(far * 0.3f, 55) * Shapes.Noise((x * 0.012f) + 8, z * 0.012f));
    }

    private static bool IsPath(float x, float z)
    {
        // bends the path, because nobody drew a line here
        var bend = MathF.Sin(z * 0.045f) * 9;
        var isHill = z is > -106 and < 84 && MathF.Abs(x + 14 - bend) < 2.6f + (Shapes.Noise(x * 0.3f, z * 0.3f) * 1.6f);
        return isHill || Vector2.Distance(new Vector2(x, z), new Vector2(-22, 22)) < 13 + (Shapes.Noise(x * 0.2f, z * 0.2f) * 5);
    }

    private static Color GetTone(float x, float z)
    {
        var tone = 0.7f + (0.3f * Shapes.Noise(x * 0.05f, z * 0.05f));
        return new Color(Vector3.Lerp(new Vector3(0.78f, 0.95f, 0.66f), new Vector3(1, 0.93f, 0.66f), Shapes.Noise((x * 0.018f) + 31, z * 0.018f)) * tone);
    }

    private void AddVillage()
    {
        const string Celts = "structures/celts/";
        const string Britons = "structures/britons/";
        Place(Celts + "stone_monument.xml", s_hill.X, s_hill.Y, 0);
        Place(Britons + "civic_centre.xml", -54, 18, 90);
        Place(Celts + "tavern.xml", 6, 20, -90);
        Place("structures/germans/great_hall.xml", -26, -14, 10);
        Place(Britons + "crannog.xml", 60, 34, -60, 0);
        Place(Celts + "dock.xml", 30, 60, 100, 0);
        Place(Britons + "blacksmith.xml", -48, 70, 150);
        Place(Britons + "market.xml", -16, 60, 180);
        Place(Britons + "temple.xml", 26, -60, -40);
        Place(Britons + "kennel.xml", -80, 48, 60);
        Place(Britons + "plot_corral.xml", -92, 24, 90);
        Place(Britons + "farmstead.xml", -100, -10, 80);
        Place(Celts + "special.xml", -124, 30, 90);
        Place("structures/gauls/wonder.xml", -96, -78, 30);
        Place("structures/gauls/theater.xml", 74, -52, -50);
        Place(Britons + "scout_tower.xml", 20, 96, 180);
        Place("structures/germans/wagon.xml", -2, 42, 60);
        Place(Celts + "small_stone_monument.xml", -34, -88, 0);
        foreach (var (x, z, turn) in new[] { (-74, -8, 60), (-62, -28, 40), (-44, -36, 20), (-2, -34, -30), (22, 2, -90), (18, 42, -110), (-38, 46, 170), (-72, 70, 140), (-28, 82, 180), (0, 78, 200), (-88, 86, 130), (-54, 94, 170) })
        {
            Place(((x + z) % 4) switch
            {
                0 => Celts + "house.xml",
                2 or -2 => Britons + "house.xml",
                _ => Celts + "longhouse.xml"
            }, x, z, turn);
        }

        foreach (var (name, x, z, turn) in new[] { ("rowboat", 38, 50, 20), ("skiff", 50, 72, 80), ("rowboat", 84, 66, 140), ("fishing_boat", 98, 40, 30) })
        {
            Place($"{Celts}{name}.xml", x, z, turn, 0);
        }

        // leads to the hill between old stones
        for (var i = 0; i < 9; i++)
        {
            var z = -46 - (i * 6.5f);
            var x = -14 + (MathF.Sin(z * 0.045f) * 9);
            Place("props/special/eyecandy/standing_stones.xml", x - 5.5f, z, Random.Next(360));
            Place("props/special/eyecandy/standing_stones.xml", x + 5.5f, z, Random.Next(360));
        }

        foreach (var (name, x, z) in new[] { ("hay_cart", -84, 6), ("hay_large", -90, -28), ("barrel_a", -4, 12), ("barrel_a", -3, 14), ("basket_celt_a", -10, 48), ("unyoked_chariot_celt", -40, 4),
            ("woodcord", 12, 34), ("woodcord", -66, 60), ("handcart_1", -8, 30), ("well_1_a", -20, 38) })
        {
            Place($"props/special/eyecandy/{name}.xml", x, z, Random.Next(360));
        }
    }

    private void AddPlants()
    {
        string[] trees = ["oak_new", "oak_large", "oak_old", "oak_holly", "european_beech", "euro_birch_tree", "elm", "apple", "apple_bloom", "pine_w"];
        string[] plants = ["ferns", "ferns", "bush_tempe_la_lush", "bush_tempe_me_lush", "bush_tempe_sm_lush", "bush_highlands", "grass_soft_large_tall", "grass_soft_small_tall", "grass_field_flowering_tall",
            "foliagebush", "temperate_forest_floor_grass"];
        bool IsFree(float x, float z) => GetHeight(x, z) > 1.1f && !IsPath(x, z) && !IsPath(x + 3, z) && !IsPath(x - 3, z);
        // keeps the hill and the village open, and closes the forest around
        Grow(1500, new Vector2(-10, -20), 10, 150, [.. new[] { "apple", "apple_bloom", "euro_birch_tree" }.Select(name => $"flora/trees/{name}")], [.. plants.Select(name => $"props/flora/{name}")],
            (x, z) => IsFree(x, z) && Vector2.Distance(new Vector2(x, z), s_hill) > 50);
        Grow(3800, new Vector2(0, -30), 125, 330, [.. trees.Select(name => $"flora/trees/{name}")], [.. plants.Select(name => $"props/flora/{name}"), "geology/highland1_moss", "geology/stone_granite_med"],
            (x, z) => IsFree(x, z) && Vector2.Distance(new Vector2(x, z), s_hill) > 72);
        for (var i = 0; i < 420; i++)
        {
            var angle = Random.NextSingle() * MathHelper.TwoPi;
            var place = s_lake + (new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * Random.Next(34, 72));
            if (GetHeight(place.X, place.Y) is > -0.9f and < 0.5f)
            {
                Place(i % 3 == 0 ? "props/flora/cattails.xml" : i % 3 == 1 ? "props/flora/reeds_pond_lush_a.xml" : "props/flora/reeds_pond_lush_b.xml", place.X, place.Y, Random.Next(360));
            }
        }
    }

    private void AddPeople()
    {
        const string Britons = "units/britons/";
        string[] names = [.. new[] { "citizen_female", "citizen_male", "infantry_spearman_e", "citizen_female", "citizen_male" }.Select(name => Britons + name)];
        AddWalkers(12, names, new Vector2(-22, 40), 28, 0, 5);
        AddWalkers(8, names, new Vector2(-30, 4), 22, 90, 4);
        AddStanding(Britons + "hero_infantry_swordsman_boudicca", -22, 15, 0);
        AddStanding("units/gauls/hero_infantry_swordsman_vercingetorix", s_hill.X, s_hill.Y + 8, 0);
        // stands in a circle around the two large fires
        foreach (var (fire, count, far) in new[] { (_fires[0], 9, 5.5f), (_fires[3], 12, 9) })
        {
            for (var i = 0; i < count; i++)
            {
                var turn = (i + 0.5f) * 360 / count;
                var place = Vector3.Transform(new Vector3(0, 0, far), Matrix.CreateRotationY(MathHelper.ToRadians(turn)));
                var name = (i % 4) switch
                {
                    0 => "units/gauls/infantry_carnyx_c",
                    1 => Britons + "citizen_female",
                    2 => "units/gauls/infantry_swordsman_e",
                    _ => Britons + "citizen_male"
                };
                AddStanding(name, fire.X + place.X, fire.Y + place.Z, turn + 180);
            }
        }

        foreach (var (name, x, z, walk) in new[] { ("fauna/sheep2", -112, -30, 3), ("fauna/sheep3", -116, -24, 0), ("fauna/sheep1", -108, -38, 3), ("fauna/pony", 34, -28, 3), ("fauna/horse_celtic", 42, -34, 0),
            ("fauna/horse_celtic", 38, -40, 4), ("units/britons/wolfhound", -14, 26, 4), ("units/britons/wolfhound", -74, 44, 2), ("fauna/deer1", 52, -104, 0), ("fauna/deer2", 58, -108, 4), ("fauna/pig1", -34, 60, 2),
            ("fauna/chicken", -44, 48, 2), ("fauna/rooster", -40, 54, 0), ("fauna/fox_red", 36, -84, 5) })
        {
            AddStanding(name, x, z, Random.Next(360), walk > 0 ? "Walk" : "Idle", walk);
        }
    }
}
