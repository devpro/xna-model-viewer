using Microsoft.Xna.Framework;

namespace Showroom.Worlds;

/// <summary>
/// Builds Athens on a clear day: white temples on a high rock, the town and its market below, and the harbour with its triremes.
/// </summary>
public sealed class AthensWorld : AncientBuilder
{
    private const float RockHeight = 24;
    private const float Shore = 176;
    private const float RampFoot = 24;
    private const float RampTop = -42;

    private AthensWorld(string root)
        : base(root, new Vector3(0.05f, 0.16f, 0.45f))
    {
    }

    public static World Load(string root)
    {
        var builder = new AthensWorld(root);
        builder.Build();
        return builder.World;
    }

    private void Build()
    {
        World.Props.Add(new Prop(Shapes.Ground("land", new Vector2(0, -20), 1300, 433, 13, (x, z) => GetHeight(x, z) - (GetRock(x, z) > 0.95f ? 9 : 0), GetTone,
            GetGround("aegean_anatolia/rocks_plants_01", 0.95f)), Matrix.Identity));
        // draws the rock with small squares, because its sides are steep, and hides their end under the land
        World.Props.Add(new Prop(Shapes.Ground("rock", new Vector2(0, -98), 216, 216, 16, (x, z) => GetHeight(x, z) + (GetRock(x, z) > 0.8f ? 0.05f : -3), GetStone, GetGround("medit_cliff_greek", 0.9f)), Matrix.Identity));
        Lay("aegean_anatolia/paving_01", new Vector2(0, -98), 170, 170, 7, (x, z) => GetRock(x, z) > 1.12f);
        Lay("aegean_anatolia/paving_03", new Vector2(0, 60), 250, 250, 6, IsStreet);
        AddSea(new Vector2(0, 560), 1100, 0, new Vector3(0.012f, 0.1f, 0.15f));
        AddRock();
        AddTown();
        AddPlants();
        AddPeople();
        World.WalkSpeed = 14;
        World.Mood = new Mood
        {
            Sun = Vector3.Normalize(new Vector3(-0.55f, 0.62f, 0.6f)),
            SunColor = new Vector3(4.3f, 3.8f, 3),
            Zenith = new Vector3(0.05f, 0.2f, 0.58f),
            Horizon = new Vector3(0.52f, 0.68f, 0.86f),
            Ground = new Vector3(0.24f, 0.2f, 0.14f),
            Fog = new Vector3(0.5f, 0.62f, 0.76f),
            FogDensity = 0.0009f,
            FogHeight = 0.01f,
            Clouds = 0.3f,
            ShadowRange = 300,
            Exposure = 0.38f,
            ShadeRadius = 1.6f,
            Ambient = 0.7f,
            Saturation = 1.12f
        };
    }

    // tells how far a place is inside the rock: one at the edge, more in the middle
    private static float GetRock(float x, float z)
    {
        var away = new Vector2(x / 78, (z + 98) / 60).Length();
        return 2 - away + ((Shapes.Noise(x * 0.06f, z * 0.06f) - 0.5f) * 0.22f);
    }

    /// <summary>
    /// Gives the land with its rock, and the ramp that climbs to the gate of the temples.
    /// </summary>
    protected override float GetHeight(float x, float z)
    {
        var shore = MathHelper.SmoothStep(3, -7, (z - Shore) / 12);
        var rock = MathHelper.SmoothStep(0, RockHeight - 3, (GetRock(x, z) - 0.84f) / 0.22f);
        var rough = (Shapes.Noise(x * 0.16f, z * 0.16f) - 0.5f) * 5 * MathF.Max(0, 1 - MathF.Abs((rock / 10.5f) - 1));
        var ramp = Math.Clamp((RampFoot - z) / (RampFoot - RampTop), 0, 1) * (RockHeight - 3);
        var onRamp = z > RampTop - 14 ? Math.Clamp((13 - MathF.Abs(x)) / 3, 0, 1) : 0;
        var far = MathF.Max(0, MathF.Sqrt((x * x * 0.7f) + ((z + 60) * (z + 60))) - 230) * (z > Shore - 20 ? 0 : Math.Clamp((Shore - 20 - z) / 60, 0, 1));
        var folds = 1 - MathF.Abs((2 * Shapes.Noise((x * 0.008f) + 40, z * 0.009f)) - 1);
        return shore + MathHelper.Lerp(rock + rough, ramp, onRamp) + (MathF.Min(far * 0.6f, 120) * folds * folds);
    }

    private static bool IsStreet(float x, float z)
    {
        var isSquare = MathF.Abs(x) < 34 && z is > 52 and < 104;
        return (MathF.Abs(x) < 8 && z is > -44 and < Shore - 3) || isSquare || (MathF.Abs(z - 78) < 5 && MathF.Abs(x) < 118) || (z is > Shore - 14 and < Shore - 3 && MathF.Abs(x) < 110);
    }

    private static Color GetTone(float x, float z)
    {
        var tone = 0.78f + (0.22f * Shapes.Noise(x * 0.04f, z * 0.04f));
        return new Color(new Vector3(1, 0.94f, 0.8f) * tone);
    }

    private static Color GetStone(float x, float z)
    {
        var tone = 0.76f + (0.24f * Shapes.Noise(x * 0.09f, z * 0.09f));
        return new Color(new Vector3(1, 0.95f, 0.86f) * tone);
    }

    private void AddRock()
    {
        Place("structures/athenians/propylaea.xml", 0, -58, 0);
        Place("structures/athenians/temple_athena_nike.xml", 24, -52, 0);
        Place("structures/athenians/cult_statue_athena.xml", -10, -84, 0);
        Place("structures/hellenes/temple_epic.xml", 24, -104, 0);
        Place("structures/athenians/erechtheion.xml", -36, -112, 90);
        Place("structures/hellenes/shrine_02.xml", -34, -76, 45);
        Place("structures/hellenes/cult_statue_poseidon.xml", -6, -128, 0);
        foreach (var side in new[] { -1, 1 })
        {
            for (var i = 0; i < 4; i++)
            {
                Place("props/special/eyecandy/statue_aphrodite_small.xml", side * 9.5f, 18 - (i * 15), side * -90);
            }
        }
    }

    private void AddTown()
    {
        const string Town = "structures/athenians/";
        const string Greek = "structures/hellenes/";
        Place(Town + "theater.xml", 62, -16, 20);
        Place(Town + "stoa_painted.xml", -44, 62, 90);
        Place("structures/spartans/stoa.xml", 46, 60, -90);
        Place(Town + "civil_centre.xml", -52, 98, 90);
        Place(Town + "prytaneion.xml", 50, 98, -90);
        Place(Greek + "market.xml", 0, 88, 0);
        Place(Greek + "shrine_01.xml", -46, 22, 40);
        Place(Town + "gymnasium.xml", -84, 34, 0);
        Place("structures/macedonians/library.xml", 92, 40, 0);
        Place("structures/seleucids/wonder.xml", -118, 118, 90);
        Place(Greek + "blacksmith.xml", 86, 100, 180);
        Place(Greek + "storehouse.xml", 30, 154, 180);
        Place(Greek + "farmstead.xml", 146, 60, -60);
        foreach (var (x, z, turn) in new[] { (26, 124, 180), (44, 128, 170), (62, 124, 185), (80, 130, 180), (98, 122, 200), (24, 34, 0), (74, 66, 180), (94, 68, 170), (112, 64, 190), (104, 90, 0), (54, 148, 0),
            (74, 150, 10), (94, 148, 0), (114, 140, -30), (-26, 124, 180), (-46, 128, 190), (-66, 124, 175), (-26, 146, 0), (-48, 150, 0), (-70, 148, 10), (-90, 152, 0), (-78, 64, 180), (-98, 66, 170),
            (-26, 30, 0), (-112, 60, 190), (122, 104, -90), (130, 84, -90) })
        {
            Place(Greek + "house.xml", x, z, turn);
        }

        Place(Town + "dock.xml", -34, 190, 180, 0);
        Place(Town + "dock.xml", 42, 190, 180, 0);
        Place(Town + "trireme.xml", 4, 214, 24, 0);
        Place(Town + "trireme.xml", -74, 212, -14, 0);
        Place(Town + "trireme.xml", 92, 236, 66, 0);
        Place(Town + "trireme.xml", -20, 288, 80, 0);
        Place(Greek + "merchant.xml", 74, 202, 200, 0);
        Place(Greek + "merchant.xml", -120, 250, 120, 0);
        foreach (var (x, z, turn) in new[] { (22, 196, 40), (-56, 198, 100), (112, 200, 10), (-104, 200, 70), (40, 250, 130) })
        {
            Place(Town + "fishing_boat.xml", x, z, turn, 0);
        }

        foreach (var (x, z) in new[] { (12, 110), (-13, 58), (14, 60), (22, 140), (-20, 164), (62, 166), (-60, 168) })
        {
            Place(x > 13 ? "props/special/eyecandy/crate_pile.xml" : "props/special/eyecandy/amphorae.xml", x, z, Random.Next(360));
        }
    }

    private void AddPlants()
    {
        foreach (var side in new[] { -1, 1 })
        {
            for (var i = 0; i < 6; i++)
            {
                Place("flora/trees/mediterranean_cypress_tall.xml", side * 15.5f, 34 + (i * 26), Random.Next(360));
            }

            for (var i = 0; i < 4; i++)
            {
                Place("flora/trees/olive.xml", side * 29, 58 + (i * 13), Random.Next(360));
                Place("props/flora/cypress_potted_a.xml", side * 21, 58 + (i * 13), 0);
            }
        }

        // keeps the holy olive tree of Athena, next to its temple
        Place("flora/trees/olive.xml", -52, -96, 0);
        string[] trees = ["olive", "olive", "olive", "mediterranean_cypress", "mediterranean_cypress_tall", "pine_maritime", "aleppo_pine", "carob", "cypress_mediterranean_windswept"];
        string[] plants = ["props/flora/bush_medit_la_lush", "props/flora/bush_medit_me_lush", "props/flora/bush_medit_sm_lush", "props/flora/bush_medit_underbrush", "flora/trees/lavender_bush_01",
            "props/flora/grass_medit_flowering_tall", "props/flora/plant_medit_artichoke", "props/flora/grass_soft_dry_small_tall", "geology/stone_granite_greek_med", "flora/trees/palm_medit_fan_palm"];
        Grow(3600, new Vector2(0, -10), 20, 340, [.. trees.Select(name => $"flora/trees/{name}")], plants,
            (x, z) => z < Shore - 6 && !IsStreet(x, z - 4) && !IsStreet(x, z + 4) && !IsStreet(x * 0.95f, z) && GetRock(x, z) < 0.86f && (MathF.Abs(x) > 15 || z > RampFoot || z < -160));
    }

    private void AddPeople()
    {
        const string People = "units/athenians/";
        string[] names = [.. new[] { "citizen_female", "citizen_male", "female_citizen", "healer", "trader", "citizen_male", "infantry_spearman_e" }.Select(name => People + name)];
        AddWalkers(20, names, new Vector2(0, 140), 30, 0, 5);
        AddWalkers(16, names, new Vector2(0, 0), 38, 0, 5.5f);
        AddWalkers(24, names, new Vector2(0, 78), 100, 90, 3.4f);
        AddWalkers(14, names, new Vector2(0, 167), 90, 90, 3);
        AddWalkers(8, names, new Vector2(-1, -94), 18, 0, 5);
        foreach (var side in new[] { -1, 1 })
        {
            for (var i = 0; i < 5; i++)
            {
                AddStanding(People + "infantry_spearman_e", side * 8, 10 - (i * 11), side * -90);
            }
        }

        AddStanding(People + "hero_infantry_spearman_pericles", 0, 58, 0);
        for (var i = 0; i < 9; i++)
        {
            var turn = (i * 20) - 80;
            var place = Vector3.Transform(new Vector3(0, 0, 7), Matrix.CreateRotationY(MathHelper.ToRadians(turn)));
            AddStanding(People + (i % 2 == 0 ? "citizen_male" : "citizen_female"), place.X, 58 + place.Z, turn + 180);
        }

        AddStanding(People + "hero_healer_hippocrates", -32, 22, 90);
        foreach (var (name, x, z, walk) in new[] { ("goat", 130, 30, 3), ("goat", 134, 36, 0), ("sheep2", 140, 24, 3), ("sheep2", 136, 18, 0), ("donkey", 27, 76, 0), ("donkey", 24, 160, 0), ("horse_white", -104, 86, 0),
            ("horse_white", -108, 92, 3), ("chicken", 60, 136, 2), ("mastiff", 20, 114, 4) })
        {
            AddStanding($"fauna/{name}", x, z, Random.Next(360), walk > 0 ? "Walk" : "Idle", walk);
        }
    }
}
