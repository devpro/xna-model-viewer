using Microsoft.Xna.Framework;
using ModelViewer.Scene;

namespace Showroom.Worlds;

/// <summary>
/// Builds a royal city of Persia at the end of the day: palaces on a high terrace, above a water garden and a town.
/// </summary>
public sealed class PersiaWorld : AncientBuilder
{
    private const float TerraceHeight = 8;
    private const float TerraceFront = -20;
    private const float TerraceBack = -196;
    private const float TerraceSide = 108;
    private const float StairLength = 24;
    private const float StairWidth = 14;
    private const int Stairs = 32;
    private const float PathHeight = 0.35f;

    private PersiaWorld(string root)
        : base(root, new Vector3(0.32f, 0.04f, 0.3f))
    {
    }

    public static World Load(string root)
    {
        var builder = new PersiaWorld(root);
        builder.Build();
        return builder.World;
    }

    private void Build()
    {
        AddGround();
        AddTerrace();
        AddTown();
        AddPlants();
        AddPeople();
        World.WalkSpeed = 14;
        World.Mood = new Mood
        {
            Sun = Vector3.Normalize(new Vector3(-0.72f, 0.36f, 0.6f)),
            SunColor = new Vector3(4.7f, 3.45f, 2.3f),
            Zenith = new Vector3(0.12f, 0.27f, 0.55f),
            Horizon = new Vector3(0.84f, 0.67f, 0.54f),
            Ground = new Vector3(0.26f, 0.19f, 0.12f),
            Fog = new Vector3(0.72f, 0.6f, 0.52f),
            FogDensity = 0.0012f,
            FogHeight = 0.015f,
            Clouds = 0.4f,
            Beams = 0.7f,
            ShadowRange = 280,
            Exposure = 0.44f,
            ShadeRadius = 1.6f,
            Ambient = 0.85f,
            Saturation = 1.1f
        };
    }

    /// <summary>
    /// Gives the plain, with the terrace of the palaces and the dry mountains around.
    /// </summary>
    protected override float GetHeight(float x, float z)
    {
        var inside = MathF.Min(TerraceSide - MathF.Abs(x), MathF.Min(TerraceFront - z, z - TerraceBack));
        var terrace = MathHelper.SmoothStep(0, TerraceHeight, inside / 3);
        // digs a bed below the paths, which hold the water
        var bed = MathF.Abs(x) < 10 && z is (> 8 and < 128) or (> -77 and < -41) ? -0.8f : 0;
        var far = MathF.Max(0, MathF.Sqrt((x * x * 0.7f) + ((z + 30) * (z + 30))) - 225);
        var folds = 1 - MathF.Abs((2 * Shapes.Noise((x * 0.008f) + 60, z * 0.011f)) - 1);
        var ridge = (folds * 0.7f) + (Shapes.Noise(x * 0.035f, (z * 0.035f) + 11) * 0.3f);
        return terrace + bed + (MathF.Min(far * 0.8f, 150) * ridge * ridge * MathF.Min(1, far / 60)) + (Shapes.Noise(x * 0.02f, z * 0.02f) * MathF.Min(1, far / 20) * 3);
    }

    /// <summary>
    /// Gives the height of the step below a point of the great stair, which climbs away from the town.
    /// </summary>
    public static float GetStair(float z)
    {
        var part = (TerraceFront + StairLength - z) / StairLength;
        return Math.Clamp(MathF.Ceiling(part * Stairs), 0, Stairs) * TerraceHeight / Stairs;
    }

    private void AddGround()
    {
        World.Props.Add(new Prop(Shapes.Ground("land", new Vector2(0, -30), 1300, 432, 14, GetHeight, GetTone, GetGround("desert_dirt_persia_1", 0.95f)), Matrix.Identity));
        var paving = GetGround("sahara/paving_stones_01", 0.75f);
        // makes small squares, so that the edge of the water stands straight
        for (var i = 0; i < 5; i++)
        {
            World.Props.Add(new Prop(Shapes.Ground("path", new Vector2(0, 18 + (i * 24)), 24, 96, 7, (x, z) => IsChannel(x, z) ? -0.45f : PathHeight,
                (x, z) => GetGrey(x, z, 0.78f), paving), Matrix.Identity));
        }

        // crosses the avenue, from one side of the town to the other
        for (var i = 1; i <= 6; i++)
        {
            foreach (var side in new[] { -1, 1 })
            {
                World.Props.Add(new Prop(Shapes.Ground("street", new Vector2(side * (3 + (i * 18)), 66), 18, 6, 7, (_, _) => 0.1f, (x, z) => GetGrey(x, z, 0.7f), paving),
                    Matrix.Identity));
            }
        }

        AddWater("channel", new Vector2(0, 40), 44, PathHeight - 0.2f);
        AddWater("channel", new Vector2(0, 92), 44, PathHeight - 0.2f);
    }

    // leaves a bridge in the middle, where the street crosses
    private static bool IsChannel(float x, float z) => MathF.Abs(x) < 4 && z is > 18 and < 114 && MathF.Abs(z - 66) > 4;

    private static bool IsPool(float x, float z) => MathF.Abs(x) < 7 && z is > -74 and < -44;

    private void AddWater(string name, Vector2 center, float size, float height)
    {
        var water = new ModelMaterial(name) { Color = new Vector3(0.05f, 0.13f, 0.14f), Opacity = 0.8f, AlphaMode = AlphaMode.Blend };
        World.Looks[water] = new Look { IsWater = true, HasShadow = false };
        // keeps the width of the channel, because a ground is a square
        var middle = Matrix.CreateTranslation(center.X, 0, center.Y);
        var place = Matrix.Invert(middle) * Matrix.CreateScale((name == "pool" ? 14 : 8) / size, 1, 1) * middle;
        World.Props.Add(new Prop(Shapes.Ground(name, center, size, 4, 10, (_, _) => height, (_, _) => Color.White, water), place));
    }

    // turns to bands of rock where the mountains are steep
    private Color GetTone(float x, float z)
    {
        var height = GetHeight(x, z);
        var slope = MathF.Abs(GetHeight(x + 2, z) - GetHeight(x - 2, z)) + MathF.Abs(GetHeight(x, z + 2) - GetHeight(x, z - 2));
        var tone = 0.74f + (0.26f * Shapes.Noise(x * 0.04f, z * 0.04f));
        var band = 0.5f + (0.5f * MathF.Sin((height * 0.55f) + (Shapes.Noise(x * 0.02f, z * 0.02f) * 5)));
        var rock = Vector3.Lerp(new Vector3(0.56f, 0.44f, 0.4f), new Vector3(0.82f, 0.73f, 0.66f), band);
        // grows a little grass on the plain, near the water of the town
        var plain = Vector3.Lerp(new Vector3(tone, tone * 0.95f, tone * 0.86f), new Vector3(0.62f, 0.74f, 0.42f) * tone,
            Math.Clamp(1.2f - (MathF.Abs(x) / 120), 0, 0.75f) * (z > -14 && z < 150 ? 1 : 0));
        return new Color(Vector3.Lerp(plain, rock, Math.Clamp((slope - 1.2f) / 2.5f, 0, 1)));
    }

    private static Color GetGrey(float x, float z, float least)
    {
        var tone = least + ((1 - least) * Shapes.Noise(x * 0.06f, z * 0.06f));
        return new Color(tone, tone, tone);
    }

    private void AddTerrace()
    {
        var tiles = GetGround("desert_city_tile_pers", 0.6f);
        for (var column = -3; column < 4; column++)
        {
            for (var row = 0; row < 6; row++)
            {
                var center = new Vector2(column * 30, TerraceFront - 14 - (row * 30));
                var steps = column == 0 && row is 1 or 0 ? 120 : 6;
                World.Props.Add(new Prop(Shapes.Ground("terrace", center, 30, steps, 9, (x, z) => TerraceHeight + (IsPool(x, z) ? -0.5f : 0.15f), (x, z) => GetGrey(x, z, 0.8f),
                    tiles), Matrix.Identity));
            }
        }

        AddWater("pool", new Vector2(0, -59), 30, TerraceHeight - 0.05f);
        var stone = GetGround("aegean_anatolia/paving_02", 0.7f);
        World.Props.Add(new Prop(Shapes.Ground("stair", new Vector2(0, TerraceFront + (StairLength / 2)), StairWidth * 2, 224, 6, (_, z) => GetStair(z) + 0.15f,
            (x, z) => Color.Multiply(GetGrey(x, z, 0.8f), GetStair(z - 0.13f) > GetStair(z + 0.13f) ? 0.45f : 1), stone), Matrix.Identity));

        // sinks the walls, so that only their edge stands above the terrace
        const float Sunk = TerraceHeight - 12.2f;
        foreach (var side in new[] { -1, 1 })
        {
            Place("structures/achaemenids/wall_tower.xml", side * 18.5f, TerraceFront, 0, -1);
            // moves every other wall a little, because two faces in the same place flicker
            foreach (var (x, shift) in new[] { (40, 0), (76, 0.12f), (91, 0) })
            {
                Place("structures/achaemenids/wall_long.xml", side * x, TerraceFront - shift, 0, Sunk - shift);
            }

            Place("structures/achaemenids/wall_tower.xml", side * TerraceSide, TerraceFront, 0, -1);
            for (var i = 0; i < 5; i++)
            {
                Place("structures/achaemenids/wall_long.xml", side * (TerraceSide - (i % 2 * 0.12f)), TerraceFront - 20 - (i * 34), side * 90, Sunk - (i % 2 * 0.12f));
            }

            Place("structures/achaemenids/wall_tower.xml", side * TerraceSide, TerraceBack, 0, -1);
            Place("structures/achaemenids/lamassu_plinth.xml", side * 10.5f, TerraceFront - 8, 0);
            Place("structures/achaemenids/lamassu.xml", side * 13, -80, 0);
            Place("structures/achaemenids/babylonian_tower.xml", side * 24, -84, 0);
            Place("structures/achaemenids/lamassu_small.xml", side * 9, 6, 0);
        }

        Place("structures/achaemenids/apadana.xml", 0, -102, 0);
        Place("structures/achaemenids/palace.xml", 0, -158, 0);
        Place("structures/achaemenids/hall.xml", -52, -88, 0);
        Place("structures/achaemenids/tachara.xml", 52, -88, 0);
        Place("structures/achaemenids/gardens_struct.xml", 66, -148, 0);
        Place("structures/achaemenids/temple.xml", -46, -142, 0);
        Place("structures/achaemenids/shrine.xml", -76, -120, 0);
        Place("structures/achaemenids/fortress.xml", -82, -168, 0);
        Place("structures/achaemenids/barracks.xml", -84, -52, 90);
        Place("structures/achaemenids/stable.xml", 86, -50, -90);
    }

    private void AddTown()
    {
        Place("structures/achaemenids/market.xml", 48, 42, -90);
        Place("structures/achaemenids/civil_centre.xml", -50, 40, 90);
        Place("structures/achaemenids/blacksmith.xml", 48, 88, -90);
        Place("structures/achaemenids/temple.xml", -48, 92, 90);
        Place("structures/achaemenids/ice_house.xml", 128, 38, 0);
        Place("structures/achaemenids/ice_house.xml", 146, 52, 0);
        Place("structures/achaemenids/farmstead.xml", -138, 50, 90);
        Place("structures/achaemenids/storehouse.xml", -134, 82, 90);
        foreach (var side in new[] { -1, 1 })
        {
            Place("structures/achaemenids/wall_tower.xml", side * 24, 132, 0, -2);
            foreach (var (x, z, turn) in new[] { (76, 26, 0), (96, 32, 90), (77, 48, 180), (76, 84, 0), (98, 88, 20), (74, 108, 180), (94, 112, 200), (116, 104, 240),
                (54, 116, 180) })
            {
                Place("structures/achaemenids/house.xml", side * x, z, turn * side);
            }
        }

        Place("structures/achaemenids/wall_gate.xml", 0, 132, 0);
        foreach (var (x, z, turn) in new[] { (13, 22, 90), (13.4f, 28, 80), (-13, 60, 90), (13, 72, 100), (-13.2f, 104, 90) })
        {
            Place("props/special/eyecandy/amphorae.xml", x, z, turn, PathHeight);
        }

        Place("props/special/eyecandy/produce_bins.xml", 30, 56, 0);
        Place("props/special/eyecandy/well_1_c.xml", -30, 72, 0);
    }

    private void AddPlants()
    {
        foreach (var side in new[] { -1, 1 })
        {
            // stands in line along the water, as in the gardens of the kings
            for (var i = 0; i < 11; i++)
            {
                var z = 16 + (i * 10);
                if (MathF.Abs(z - 66) < 8)
                {
                    continue;
                }

                Place(i % 2 == 0 ? "flora/trees/mediterranean_cypress_tall.xml" : "flora/trees/palm_date_new_2.xml", side * 15.5f, z, Random.Next(360));
                Place("props/flora/bush_tempe_la_lush.xml", side * 14.5f, z + 5, Random.Next(360));
                Place(i % 3 == 0 ? "flora/trees/fig.xml" : "flora/trees/palm_date_new_fruit.xml", side * (24 + (i % 2 * 4)), z + 3, Random.Next(360));
            }

            for (var i = 0; i < 4; i++)
            {
                Place("flora/trees/mediterranean_cypress.xml", side * 13, -42 - (i * 11), Random.Next(360));
                Place("props/flora/flower_bright.xml", side * 10, -46 - (i * 8), Random.Next(360));
            }

            // makes a small garden in front of each of the side palaces
            for (var i = 0; i < 24; i++)
            {
                var (x, z) = (side * (32 + (i % 6 * 7)), -42 - (i / 6 * 7));
                Place(i % 6 is 0 or 5 ? "flora/trees/mediterranean_cypress_tall.xml" : (i + (i / 6)) % 2 == 0 ? "flora/trees/fig.xml" : "props/flora/bush_tempe_la_lush.xml", x,
                    z, Random.Next(360));
                Place("props/flora/flower_bright.xml", x + 3.5f, z, Random.Next(360));
            }

            for (var i = 0; i < 6; i++)
            {
                Place("flora/trees/palm_date_new_3.xml", side * (30 + (i * 13)), -32, Random.Next(360));
            }
        }

        // grows the wheat of the town, on both sides of the houses
        for (var i = 0; i < 700; i++)
        {
            var side = i % 2 == 0 ? -1 : 1;
            var (column, row) = (i / 2 % 18, i / 36);
            Place("props/flora/grass_field_dry_tall.xml", side * (168 + (column * 3.1f)), 20 + (row * 4), Random.Next(-6, 7));
        }

        string[] trees = ["palm_date_new", "palm_date_new_2", "palm_date_new_3", "palm_date_new_4", "tamarix", "tamarix", "poplar_lombardy", "mediterranean_cypress", "fig"];
        string[] low = ["bush_desert_a", "bush_desert_dry_a", "plant_desert_a", "grass_soft_dry_large_tall", "grass_soft_dry_small_tall"];
        for (var i = 0; i < 2600; i++)
        {
            var angle = Random.NextSingle() * MathHelper.TwoPi;
            var far = 30 + (MathF.Sqrt(Random.NextSingle()) * 330);
            var (x, z) = (MathF.Cos(angle) * far * 1.1f, (MathF.Sin(angle) * far) + 20);
            // keeps the trees near the town, because the mountains are dry
            var isLow = i % 5 > 1 || far > 210;
            var place = new Vector2(x, z);
            var isTerrace = MathF.Abs(x) < TerraceSide + 8 && z < TerraceFront + 10 && z > TerraceBack - 8;
            var isStreet = (MathF.Abs(x) < 17 && z > -20 && z < 190) || (MathF.Abs(z - 66) < 11 && MathF.Abs(x) < 118);
            var isField = MathF.Abs(x) is > 160 and < 228 && z is > 14 and < 102;
            if (isTerrace || isStreet || isField
                || World.Props.Exists(prop => prop.Model.Bounds.Max.Y - prop.Model.Bounds.Min.Y > 8 && Vector2.Distance(new Vector2(prop.Place.M41, prop.Place.M43),
                    place) < (isLow ? 9 : 12)))
            {
                continue;
            }

            var isStone = isLow && i % 11 == 0;
            var kind = isStone ? $"geology/stone_desert_{(i % 2 == 0 ? "boulder" : "med")}"
                : isLow ? $"props/flora/{low[Random.Next(low.Length)]}"
                : $"flora/trees/{trees[Random.Next(trees.Length)]}";
            Place($"{kind}.xml", x, z, Random.Next(360));
        }
    }

    private void AddPeople()
    {
        foreach (var side in new[] { -1, 1 })
        {
            // guards each part of the stair
            for (var i = 0; i < 6; i++)
            {
                var z = TerraceFront + 1.5f + (i * 4);
                AddActor(i % 2 == 0 ? "units/achaemenids/infantry_spearman_e.xml" : "units/achaemenids/infantry_archer_e.xml", "Idle",
                    _ => Matrix.CreateRotationY(side * -MathHelper.PiOver2) * Matrix.CreateTranslation(side * 11.5f, GetStair(z) + 0.15f, z));
            }

            for (var i = 0; i < 10; i++)
            {
                var (x, z) = (side * (10 + (i / 5 * 2.4f)), -38 - (i % 5 * 8f));
                AddActor("units/achaemenids/infantry_spearman_e.xml", "Idle", _ => Matrix.CreateRotationY(side * -MathHelper.PiOver2) * Matrix.CreateTranslation(x,
                    TerraceHeight + 0.15f, z));
            }

            AddActor("units/achaemenids/healer.xml", "Idle", _ => Matrix.CreateRotationY(side * -0.4f) * Matrix.CreateTranslation(side * 2.6f, TerraceHeight + 0.15f, -79));
        }

        AddActor("units/achaemenids/hero_infantry_archer_xerxes.xml", "Idle", _ => Matrix.CreateTranslation(0, TerraceHeight + 0.15f, -78));
        string[] people = ["citizen_female", "citizen_male", "trader", "female_citizen", "healer", "infantry_spearman_c2", "trader"];
        for (var i = 0; i < 34; i++)
        {
            var name = $"units/achaemenids/{people[i % people.Length]}.xml";
            var start = i * 19.7f;
            if (i % 3 > 0)
            {
                var radius = 6 + (i % 4 * 1.4f);
                AddActor(name, "Walk", time => NileWorld.GetPath(start + (time * 1.45f), 54, radius) * Matrix.CreateTranslation(0, PathHeight, 66));
            }
            else
            {
                var radius = 1.8f + (i % 4 * 0.6f);
                AddActor(name, "Walk", time => GetStreet(NileWorld.GetPath(start + (time * 1.45f), 104,
                    radius) * Matrix.CreateRotationY(MathHelper.PiOver2) * Matrix.CreateTranslation(0, 0, 66)));
            }
        }

        (string Name, string Clip, float X, float Z)[] animals =
        [
            ("camel", "Idle", 32, 60), ("camel", "Idle", 35, 63), ("camel", "Walk", 128, 80), ("donkey", "Idle", 29, 62), ("goat", "Idle", -126, 60), ("goat", "Walk", -124, 68),
            ("sheep1", "Idle", -122, 64),
            ("sheep1", "Walk", -128, 72), ("horse_bay_01", "Idle", 74, -46), ("horse_bay_01", "Idle", 73, -54), ("peacock", "Idle", 16, -52), ("peacock", "Walk", -20, -60),
            ("lion", "Walk", 60, 200),
            ("gazelle", "Idle", -70, 190), ("gazelle", "Walk", -80, 184), ("gazelle", "Idle", -76, 196), ("chicken", "Walk", 64, 70), ("elephant_african_bush", "Idle", -32, 58)
        ];
        foreach (var (name, clip, x, z) in animals)
        {
            var turn = Random.NextSingle() * MathHelper.TwoPi;
            var height = GetHeight(x, z) + 0.15f;
            AddActor($"fauna/{name}.xml", clip, time => (clip == "Walk" ? MeadowWorld.GetWalk(turn + (time * 0.16f),
                4) : Matrix.CreateRotationY(turn)) * Matrix.CreateTranslation(x, height, z));
        }
    }

    // climbs on the bridge, which is higher than the street
    private static Matrix GetStreet(Matrix place)
    {
        place.M42 = MathHelper.SmoothStep(PathHeight, 0.1f, (MathF.Abs(place.M41) - 11.6f) / 0.8f);
        return place;
    }
}
