using Microsoft.Xna.Framework;

namespace Showroom.Worlds;

/// <summary>
/// Builds Carthage in the evening: the round harbour of the war ships, with the hill of the palaces behind and the sea in front.
/// </summary>
public sealed class CarthageWorld : AncientBuilder
{
    private const float IslandRadius = 31;
    private const float QuayRadius = 86;
    private const float Quay = 1.6f;
    private const float Shore = 150;

    private CarthageWorld(string root)
        : base(root, new Vector3(0.5f, 0.06f, 0.16f))
    {
    }

    public static World Load(string root)
    {
        var builder = new CarthageWorld(root);
        builder.Build();
        return builder.World;
    }

    private void Build()
    {
        World.Props.Add(new Prop(Shapes.Ground("land", new Vector2(0, -20), 1300, 433, 13, (x, z) => GetHeight(x, z) - (MathF.Abs(x) < 118 && z is > -118 and < 176 ? 9 : 0), GetTone,
            GetGround("medit_dirt_e", 0.95f)), Matrix.Identity));
        // draws the harbour with small squares, so that its edge is a clean circle
        var stone = GetGround("aegean_anatolia/paving_02", 0.8f);
        World.Props.Add(new Prop(Shapes.Ground("harbour", new Vector2(0, 0), 244, 488, 7, GetHeight, GetGrey, stone), Matrix.Identity));
        World.Props.Add(new Prop(Shapes.Ground("mole", new Vector2(0, 244), 244, 244, 7, (x, z) => z > 180 ? -9 : GetHeight(x, z), GetGrey, stone), Matrix.Identity));
        Lay("aegean_anatolia/paving_03", new Vector2(0, -180), 200, 100, 6, (x, z) => IsStreet(x, z) && z < -122);
        AddSea(new Vector2(0, 0), 1300, 0, new Vector3(0.02f, 0.12f, 0.16f));
        AddHarbour();
        AddTown();
        AddPlants();
        AddPeople();
        World.WalkSpeed = 14;
        World.Mood = new Mood
        {
            Sun = Vector3.Normalize(new Vector3(-0.75f, 0.3f, 0.45f)),
            SunColor = new Vector3(5, 3.1f, 1.75f),
            Zenith = new Vector3(0.08f, 0.2f, 0.52f),
            Horizon = new Vector3(0.95f, 0.62f, 0.42f),
            Ground = new Vector3(0.24f, 0.16f, 0.12f),
            Fog = new Vector3(0.66f, 0.46f, 0.38f),
            FogDensity = 0.0009f,
            FogHeight = 0.012f,
            Clouds = 0.5f,
            Beams = 0.5f,
            ShadowRange = 300,
            Exposure = 0.42f,
            ShadeRadius = 1.6f,
            Ambient = 0.8f,
            Saturation = 1.18f
        };
    }

    /// <summary>
    /// Tells where the sea goes: around the island, and through the channel. A road joins the island to the town.
    /// </summary>
    public static bool IsWater(float x, float z)
    {
        var far = MathF.Sqrt((x * x) + (z * z));
        var isRoad = MathF.Abs(x) < 5 && z < 0;
        return (far is > IslandRadius and < QuayRadius && !isRoad) || (MathF.Abs(x) < 16 && z > IslandRadius) || z > Shore;
    }

    // climbs to the hill of the palaces, in the north of the harbour
    protected override float GetHeight(float x, float z)
    {
        if (IsWater(x, z))
        {
            return -7;
        }

        var hill = MathHelper.SmoothStep(0, 20, (90 - new Vector2(x * 0.72f, z + 214).Length()) / 62);
        var far = MathF.Max(0, MathF.Sqrt((x * x * 0.8f) + ((z + 60) * (z + 60))) - 250);
        return Quay + hill + (MathF.Min(far * 0.4f, 70) * Shapes.Noise((x * 0.01f) + 5, z * 0.01f) * Math.Clamp((120 - z) / 60, 0, 1));
    }

    private static bool IsStreet(float x, float z) => (MathF.Abs(x) < 7 && z is > -205 and < -80) || (MathF.Abs(z + 126) < 5 && MathF.Abs(x) < 95);

    private static Color GetTone(float x, float z)
    {
        var tone = 0.76f + (0.24f * Shapes.Noise(x * 0.05f, z * 0.05f));
        return new Color(new Vector3(1, 0.93f, 0.8f) * tone);
    }

    private void AddHarbour()
    {
        const string Town = "structures/carthaginians/";
        Place(Town + "super_dock.xml", 0, 4, 0);
        // puts the ships in a ring around the island, each one with its side to the quay
        for (var i = 0; i < 11; i++)
        {
            var angle = MathHelper.ToRadians(28 + (i * 30.4f));
            var (x, z) = (MathF.Sin(angle) * 67, MathF.Cos(angle) * 67);
            var kind = i % 3 == 0 ? "trireme" : "bireme";
            if (MathF.Abs(x) > 14 || z > 0)
            {
                Place($"{Town}{kind}.xml", x, z, MathHelper.ToDegrees(angle) + 90 + ((i % 3) - 1) * 5, 0);
            }
        }

        Place(Town + "quinquereme.xml", 2, 128, 4, 0);
        Place(Town + "quinquereme.xml", 76, 206, 60, 0);
        Place(Town + "trireme.xml", -62, 196, -50, 0);
        Place(Town + "merchant_ship.xml", -8, 214, 30, 0);
        Place(Town + "merchant_ship.xml", -120, 178, 90, 0);
        Place(Town + "merchant_ship.xml", 128, 172, 80, 0);

        // turns the houses of the quay toward the water
        string[] ring = ["storehouse", "apartment", "house", "market_old", "apartment", "house", "embassy_italic", "apartment", "storehouse", "house", "temple", "apartment", "embassy_iberian", "house"];
        for (var i = 0; i < 28; i++)
        {
            var angle = MathHelper.ToRadians(16 + (i * 12.2f));
            var (x, z) = (MathF.Sin(angle) * 108, MathF.Cos(angle) * 108);
            if (MathF.Abs(x) > 24 || z > 0)
            {
                Place($"{Town}{ring[i % ring.Length]}.xml", x, z, MathHelper.ToDegrees(angle) + 180);
            }
        }

        foreach (var side in new[] { -1, 1 })
        {
            Place(Town + "wall_tower.xml", side * 24, 140, 0, -4);
            for (var i = 0; i < 4; i++)
            {
                // moves every other wall a little, because two faces in the same place flicker
                Place(Town + "wall_long.xml", side * (48 + (i * 36)), 140 + (i % 2 * 0.12f), 0, -4 - (i % 2 * 0.12f));
            }

            Place(Town + "wall_tower.xml", side * 192, 140, 0, -4);
        }
    }

    private void AddTown()
    {
        const string Town = "structures/carthaginians/";
        Place(Town + "wonder.xml", 0, -236, 0);
        Place(Town + "palace.xml", 44, -212, -30);
        Place(Town + "government_centre.xml", -46, -212, 30);
        Place(Town + "temple_big.xml", 26, -178, -20);
        Place(Town + "cenotaph.xml", -26, -176, 0);
        Place(Town + "civil_centre.xml", -34, -152, 90);
        Place(Town + "market.xml", 34, -148, -90);
        Place(Town + "tophet.xml", 88, -152, -30);
        Place(Town + "barracks.xml", -84, -154, 40);
        Place(Town + "stable_elephant.xml", -132, -112, 60);
        Place(Town + "fortress.xml", 146, -92, -60);
        Place(Town + "embassy_celtic.xml", 118, -140, -30);
        Place(Town + "farmstead.xml", -158, -50, 90);
        foreach (var side in new[] { -1, 1 })
        {
            foreach (var (x, z, turn) in new[] { (60, -140, 0), (76, -138, 10), (64, -172, 0), (80, -184, -20), (96, -118, -40), (112, -100, -50), (134, 0, -90), (136, 20, -90), (134, 42, -90), (138, 62, -90),
                (128, 84, -100), (132, -24, -90), (128, -46, -80), (152, 10, -90), (154, 34, -80), (152, 54, -90), (112, 108, -120), (90, 122, 180), (68, 122, 180), (48, 120, 180) })
            {
                Place(Town + ((int)(x + z) % 3 == 0 ? "apartment.xml" : "house.xml"), side * x, z, turn * side);
            }
        }

        foreach (var (x, z) in new[] { (30, -86), (-32, -86), (90, 8), (-90, 14), (88, 40), (-86, -36), (92, -20), (-84, 46) })
        {
            Place(x > 0 ? "props/special/eyecandy/crate_pile.xml" : "props/special/eyecandy/amphorae.xml", x * 1.03f, z * 1.03f, Random.Next(360));
        }
    }

    private void AddPlants()
    {
        foreach (var side in new[] { -1, 1 })
        {
            for (var i = 0; i < 8; i++)
            {
                Place("flora/trees/palm_cretan_date.xml", side * 10, -98 - (i * 13), Random.Next(360));
            }
        }

        string[] trees = ["palm_cretan_date", "palm_date_new", "palm_date_new_2", "olive", "carob", "fig", "mediterranean_cypress", "aleppo_pine", "cedar_atlas", "tamarix"];
        string[] plants = ["props/flora/bush_medit_la_lush", "props/flora/bush_medit_me_lush", "props/flora/bush_medit_underbrush", "props/flora/grass_soft_dry_small_tall", "flora/trees/palm_medit_fan_palm",
            "props/flora/grass_medit_flowering_tall", "geology/stone_desert_med", "flora/trees/lavender_bush_01"];
        Grow(3000, new Vector2(0, -50), 60, 330, [.. trees.Select(name => $"flora/trees/{name}")], plants,
            (x, z) => z < Shore - 18 && new Vector2(x, z).Length() > 120 && !IsStreet(x, z - 4) && !IsStreet(x, z + 4) && !IsStreet(x * 0.92f, z));
    }

    private void AddPeople()
    {
        const string People = "units/carthaginians/";
        string[] names = [.. new[] { "citizen_male", "citizen_female", "trader", "female_citizen", "healer", "infantry_spearman_e", "citizen_male" }.Select(name => People + name)];
        AddWalkers(20, names, new Vector2(0, -120), 72, 0, 3.4f);
        AddWalkers(18, names, new Vector2(0, -126), 84, 90, 3);
        // walks on the quay, all around the harbour
        for (var i = 0; i < 22; i++)
        {
            var (half, x) = (30 + (i % 4 * 5), i % 2 == 0 ? 91.5f : -91.5f);
            var start = i * 23f;
            var radius = 0.7f + (i % 3 * 0.6f);
            AddActor($"{names[i % names.Length]}.xml", "Walk", time => NileWorld.GetPath(start + (time * 1.4f), half * 0.55f, radius) * Matrix.CreateTranslation(x + (x > 0 ? 2 : -2), Quay, 0));
        }

        foreach (var side in new[] { -1, 1 })
        {
            for (var i = 0; i < 5; i++)
            {
                AddStanding(People + (i % 2 == 0 ? "infantry_spearman_e" : "infantry_archer_e"), side * 4, -46 - (i * 9), side * -90);
            }

            AddStanding(People + "elephantry_c_m", side * 13, -140, side * -90);
        }

        AddStanding(People + "hero_infantry_swordsman_hannibal", 0, -92, 0);
        foreach (var (name, x, z, walk) in new[] { ("elephant_african_bush", -112, -84, 4), ("camel", 22, -128, 0), ("camel", 26, -132, 0), ("donkey", -22, -130, 0), ("goat", -150, -70, 3), ("horse_white", 126, -76, 3) })
        {
            AddStanding($"fauna/{name}", x, z, Random.Next(360), walk > 0 ? "Walk" : "Idle", walk);
        }
    }
}
