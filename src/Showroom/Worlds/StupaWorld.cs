using Microsoft.Xna.Framework;

namespace Showroom.Worlds;

/// <summary>
/// Builds a holy town of the Mauryas in the jungle: a great stupa at the end of an avenue, where elephants walk to the river.
/// </summary>
public sealed class StupaWorld : AncientBuilder
{
    private const float Shore = 118;

    private StupaWorld(string root)
        : base(root, new Vector3(0.62f, 0.16f, 0.05f))
    {
    }

    public static World Load(string root)
    {
        var builder = new StupaWorld(root);
        builder.Build();
        return builder.World;
    }

    private void Build()
    {
        World.Props.Add(new Prop(Shapes.Ground("jungle", new Vector2(0, -20), 1200, 400, 13, GetHeight, GetTone, GetGround("india/grass_02", 0.95f)), Matrix.Identity));
        Lay("india/paving_01", new Vector2(0, -5), 250, 125, 7, IsStreet);
        AddSea(new Vector2(0, 380), 1000, 0, new Vector3(0.05f, 0.11f, 0.07f));
        AddTown();
        AddPlants();
        AddPeople();
        World.WalkSpeed = 14;
        World.Mood = new Mood
        {
            Sun = Vector3.Normalize(new Vector3(0.7f, 0.42f, 0.5f)),
            SunColor = new Vector3(4.6f, 3.6f, 2.3f),
            Zenith = new Vector3(0.14f, 0.3f, 0.5f),
            Horizon = new Vector3(0.72f, 0.68f, 0.5f),
            Ground = new Vector3(0.16f, 0.17f, 0.07f),
            Fog = new Vector3(0.55f, 0.56f, 0.4f),
            FogDensity = 0.0024f,
            FogHeight = 0.02f,
            Clouds = 0.45f,
            Beams = 0.9f,
            ShadowRange = 260,
            Exposure = 0.46f,
            ShadeRadius = 1.6f,
            Ambient = 0.85f,
            Saturation = 1.12f
        };
    }

    // goes down to the river, and up to green hills far behind the stupa
    protected override float GetHeight(float x, float z)
    {
        var bank = MathHelper.SmoothStep(2.6f, -6, (z - Shore - (Shapes.Noise(x * 0.02f, 3) * 14)) / 16);
        var far = MathF.Max(0, MathF.Sqrt((x * x * 0.8f) + ((z + 60) * (z + 60))) - 210);
        var hills = MathF.Min(far * 0.45f, 90) * Shapes.Noise((x * 0.011f) + 20, z * 0.011f) * (z > Shore ? 0 : 1);
        // lifts the stupa, so that it stands above the trees and the elephants of the avenue
        var mound = MathHelper.SmoothStep(0, 9, (62 - Vector2.Distance(new Vector2(x, z), new Vector2(0, -86))) / 24);
        return bank + hills + mound;
    }

    private static bool IsStreet(float x, float z)
    {
        var round = Vector2.Distance(new Vector2(x, z), new Vector2(0, -86));
        return (MathF.Abs(x) < 9 && z is > -60 and < Shore) || round < 42 || (MathF.Abs(z - 30) < 6 && MathF.Abs(x) < 112);
    }

    // leaves bare earth where people walk, around the streets
    private static Color GetTone(float x, float z)
    {
        var tone = 0.72f + (0.28f * Shapes.Noise(x * 0.05f, z * 0.05f));
        var town = Math.Clamp(1.4f - (Vector2.Distance(new Vector2(x, z), new Vector2(0, 0)) / 130), 0, 1) * Shapes.Noise(x * 0.07f, (z * 0.07f) + 9);
        return new Color(Vector3.Lerp(new Vector3(0.8f, 0.95f, 0.68f), new Vector3(1, 0.82f, 0.62f), town) * tone);
    }

    private void AddTown()
    {
        const string Town = "structures/mauryas/";
        Place(Town + "big_stupa.xml", 0, -86, 0);
        Place(Town + "palace.xml", 0, -154, 0);
        foreach (var side in new[] { -1, 1 })
        {
            Place(Town + "temple.xml", side * 50, -72, side * -90);
            Place(Town + "temple.xml", side * 48, -110, side * -90);
            Place(Town + "tower_double.xml", side * 17, -42, 0);
            Place(Town + "tower_double.xml", side * 17, 100, 0);
            foreach (var (x, z, turn) in new[] { (28, 46, 180), (46, 48, 170), (62, 47, 185), (80, 46, 180), (30, 64, -90), (48, 68, 10), (68, 70, 0), (88, 66, 30), (30, 82, -90), (54, 88, 180),
                (76, 90, 200), (96, 20, 0), (104, 44, 180) })
            {
                Place(Town + "house.xml", side * x, z, turn * side);
            }
        }

        Place(Town + "civil_centre.xml", -36, 2, 90);
        Place(Town + "market.xml", 36, 4, -90);
        Place(Town + "fortress.xml", -66, -160, 45);
        Place(Town + "stable_elephant.xml", 76, 0, 0);
        Place(Town + "barracks.xml", -78, 2, 0);
        Place(Town + "blacksmith.xml", -88, -38, 90);
        Place(Town + "misc_structure_01.xml", 62, -156, 0);
        Place(Town + "farmstead.xml", 116, 74, -60);
        Place(Town + "storehouse.xml", 24, 106, 180);
        Place(Town + "dock.xml", -34, 134, 180, 0);
        Place(Town + "merchant_ship.xml", -8, 158, 70, 0);
        Place(Town + "merchant_ship.xml", 66, 176, 110, 0);
        Place(Town + "fishing_ship.xml", 30, 148, 100, 0);
        Place(Town + "fishing_ship.xml", -78, 156, 60, 0);
    }

    private void AddPlants()
    {
        // stands above the avenue, as the holy trees of the old towns
        foreach (var side in new[] { -1, 1 })
        {
            for (var i = 0; i < 7; i++)
            {
                Place(i % 2 == 0 ? "flora/trees/palm_areca.xml" : "flora/trees/palm_palmyra.xml", side * 13.5f, -30 + (i * 19), Random.Next(360));
                Place("props/flora/shrub_tropic_plant_flower.xml", side * 12.5f, -21 + (i * 19), Random.Next(360));
            }

            Place("flora/trees/banyan.xml", side * 58, -34, Random.Next(360));
        }

        string[] low = ["bush_tropic_a", "bush_tropic_b", "plant_tropic_a", "plant_tropic_large", "shrub_fanpalm", "shrub_tropic_palm", "shrub_tropic_plant_a", "shrub_tropic_plant_b",
            "shrub_tropic_plant_flower", "grass_tropic_field_tall", "grass_tropical", "ferns"];
        string[] trees = ["banyan", "teak", "teak", "banana", "palm_areca", "palm_tropical", "palm_tropical_tall", "palm_palmyra", "strangler", "bamboo"];
        string[] plants = [.. low.Select(name => $"props/flora/{name}")];
        Grow(5200, new Vector2(0, -30), 24, 330, [.. trees.Select(name => $"flora/trees/{name}")], plants, (x, z) => !IsStreet(x * 0.94f, z) && !IsStreet(x, z - 5) && !IsStreet(x, z + 5) && z < Shore + 4);
        for (var i = 0; i < 260; i++)
        {
            var x = Random.Next(-220, 220);
            var z = Shore + 5 + (Shapes.Noise(x * 0.02f, 3) * 14) + (Random.NextSingle() * 6);
            if (MathF.Abs(x) > 12 && MathF.Abs(x + 34) > 18)
            {
                Place(i % 9 == 0 ? "flora/trees/mangrove.xml" : i % 2 == 0 ? "props/flora/reeds_pond_lush_a.xml" : "props/flora/cattails.xml", x, z, Random.Next(360));
            }

            if (i % 4 == 0 && MathF.Abs(x) > 24)
            {
                Place("props/flora/pond_lillies_large.xml", x, z + 11, Random.Next(360), 0.03f);
            }
        }
    }

    private void AddPeople()
    {
        const string People = "units/mauryas/";
        string[] names = [.. new[] { "citizen_female", "citizen_male", "healer", "female_citizen", "trader", "infantry_spearman_e" }.Select(name => People + name)];
        AddWalkers(26, names, new Vector2(0, 24), 78, 0, 6.5f);
        AddWalkers(22, names, new Vector2(0, 30), 100, 90, 3.5f);
        AddWalkers(5, [People + "support_elephant", People + "elephantry_archer_e_m"], new Vector2(0, 30), 66, 0, 2.6f, 1.2f);
        // walks around the stupa, always with the holy building on the right
        for (var i = 0; i < 14; i++)
        {
            var start = i * MathHelper.TwoPi / 14;
            AddActor(People + (i % 3 == 0 ? "healer.xml" : "citizen_female.xml"), "Walk",
                time => MeadowWorld.GetWalk(start + (time * 1.4f / 36), 36) * Matrix.CreateTranslation(0, GetHeight(0, -86) + 0.12f, -86));
        }

        foreach (var side in new[] { -1, 1 })
        {
            for (var i = 0; i < 5; i++)
            {
                AddStanding(People + (i % 2 == 0 ? "infantry_maceman_c" : "infantry_swordsman_e"), side * 8, -48 + (i * 9), side * -90);
            }

            AddStanding(People + "support_elephant", side * 12, 88, side * -90);
        }

        AddStanding(People + "hero_infantry_archer_ashoka", 0, -46, 0);
        foreach (var (name, x, z, walk) in new[] { ("elephant_asian", 62, 24, 0), ("elephant_asian", 90, 22, 0), ("elephant_asian", 128, 8, 6), ("zebu", -98, 60, 3), ("zebu", -108, 54, 0),
            ("zebu", 108, 60, 0), ("peacock", 16, 8, 2), ("peacock", -15, -20, 0), ("peacock", 21, -58, 3), ("tiger", -128, -60, 6), ("deer1", 122, -70, 4), ("deer1", 128, -64, 0) })
        {
            AddStanding($"fauna/{name}", x, z, Random.Next(360), walk > 0 ? "Walk" : "Idle", walk);
        }
    }
}
