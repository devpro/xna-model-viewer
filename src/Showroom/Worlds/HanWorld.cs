using Microsoft.Xna.Framework;
using ModelViewer.Scene;

namespace Showroom.Worlds;

/// <summary>
/// Builds a town of the Han in a misty valley, between terraces of rice and a lake.
/// </summary>
public sealed class HanWorld : AncientBuilder
{
    private const float WaterLevel = -0.9f;
    private const float TerraceStart = 132;
    private const float TerraceWidth = 24;
    private const float TerraceRise = 2.6f;
    private const int Terraces = 6;

    private static readonly Vector2 s_lake = new(186, 5);

    private HanWorld(string root)
        : base(root, new Vector3(0.45f, 0.03f, 0.02f))
    {
    }

    public static World Load(string root)
    {
        var builder = new HanWorld(root);
        builder.Build();
        return builder.World;
    }

    private void Build()
    {
        AddGround();
        AddTown();
        AddRice();
        AddLake();
        AddPlants();
        AddPeople();
        World.WalkSpeed = 14;
        World.Mood = new Mood
        {
            Sun = Vector3.Normalize(new Vector3(0.75f, 0.42f, 0.35f)),
            SunColor = new Vector3(4.2f, 3.1f, 2.1f),
            Zenith = new Vector3(0.16f, 0.29f, 0.5f),
            Horizon = new Vector3(0.74f, 0.7f, 0.66f),
            Ground = new Vector3(0.16f, 0.17f, 0.11f),
            Fog = new Vector3(0.68f, 0.67f, 0.66f),
            FogDensity = 0.0019f,
            FogHeight = 0.02f,
            Clouds = 0.5f,
            Beams = 0.9f,
            ShadowRange = 280,
            Exposure = 0.46f,
            ShadeRadius = 1.6f,
            Ambient = 0.9f,
            Saturation = 1.12f
        };
    }

    /// <summary>
    /// Gives the floor of the valley, with the terraces to the west, the lake to the east and the mountains around.
    /// </summary>
    protected override float GetHeight(float x, float z)
    {
        var lake = Vector2.Distance(new Vector2(x, z), s_lake);
        // leaves an island in the middle of the lake
        var shore = MathF.Max(MathHelper.SmoothStep(0, 1, (lake - 70) / 14), MathHelper.SmoothStep(1.25f, 0, (lake - 13) / 9));
        var edge = MathHelper.SmoothStep(1, 0, (MathF.Abs(z) - 112) / 30);
        var steps = Math.Clamp((-x - TerraceStart) / TerraceWidth, 0, Terraces);
        // climbs in the last part of each step, so that the rest of it is flat
        var terrace = (MathF.Floor(steps) + MathHelper.SmoothStep(0, 1, ((steps % 1) - 0.84f) / 0.16f)) * TerraceRise * edge;
        var far = MathF.Max(0, MathF.Sqrt((x * x * 0.62f) + (z * z)) - 205);
        var ridge = (Shapes.Noise((x * 0.011f) + 40, z * 0.011f) * 0.75f) + (Shapes.Noise(x * 0.034f, (z * 0.034f) + 17) * 0.25f);
        var mountain = MathF.Min(far * 1.1f, 190) * ridge * ridge * 1.5f * MathF.Min(1, far / 50);
        return shore < 1 ? MathHelper.Lerp(-6, 0.4f, shore) : MathF.Max(terrace, 0) + mountain + (shore > 1 ? 0.9f : 0);
    }

    private static float GetTerrace(int step) => step * TerraceRise;

    private void AddGround()
    {
        var grass = GetGround("temperate/grass_02", 0.95f);
        World.Props.Add(new Prop(Shapes.Ground("land", Vector2.Zero, 1200, 400, 12, GetHeight, GetTone, grass), Matrix.Identity));
        var paving = GetGround("temperate/paving_002", 0.75f);
        var square = GetGround("temperate/paving_003", 0.75f);
        for (var i = 0; i < 8; i++)
        {
            AddPaving(paving, 0, 106 - (i * 20), 20);
        }

        foreach (var x in new[] { -30, 0, 30 })
        {
            AddPaving(square, x, -34, 30, 0.14f);
        }

        // leads to the terraces and to the lake
        for (var i = 1; i <= 5; i++)
        {
            AddPaving(paving, i * 20, 30, 20);
            AddPaving(paving, i * -20, 30, 20);
        }

        void AddPaving(ModelMaterial material, float x, float z, float size, float height = 0.1f)
        {
            World.Props.Add(new Prop(Shapes.Ground("paving", new Vector2(x, z), size, 8, 8, (_, _) => height, (a, b) => GetGrey(a, b, 0.75f), material), Matrix.Identity));
        }
    }

    // turns to bare rock where the mountains are steep
    private Color GetTone(float x, float z)
    {
        var slope = MathF.Abs(GetHeight(x + 2, z) - GetHeight(x - 2, z)) + MathF.Abs(GetHeight(x, z + 2) - GetHeight(x, z - 2));
        var tone = 0.72f + (0.28f * Shapes.Noise(x * 0.05f, z * 0.05f));
        return new Color(Vector3.Lerp(new Vector3(tone * 0.92f, tone, tone * 0.78f), new Vector3(0.52f, 0.47f, 0.44f), Math.Clamp((slope - 2.6f) / 4, 0, 1)));
    }

    private static Color GetGrey(float x, float z, float least)
    {
        var tone = least + ((1 - least) * Shapes.Noise(x * 0.06f, z * 0.06f));
        return new Color(tone, tone, tone);
    }

    private void AddTown()
    {
        Place("structures/han/imperial_court.xml", 0, -72, 0);
        Place("structures/han/wonder.xml", 0, -132, 0);
        Place("structures/han/imperial_ministry.xml", -62, -34, 90);
        Place("structures/han/imperial_ministry.xml", 62, -34, -90);
        Place("structures/han/academy.xml", -36, 4, 90);
        Place("structures/han/market.xml", 36, 2, -90);
        Place("structures/han/temple.xml", -38, 62, 90);
        Place("structures/han/barracks.xml", 38, 62, -90);
        Place("structures/han/civil_centre.xml", 60, -98, -40);
        Place("structures/han/shrine.xml", -58, -92, 30);
        Place("structures/han/forge.xml", 68, 6, 0);
        Place("structures/han/storehouse.xml", 82, 54, 180);
        Place("structures/han/farmstead.xml", -108, 6, 90);
        Place("structures/han/storehouse.xml", -108, 54, 90);
        Place("structures/han/corral.xml", -112, -26, 90);
        Place("structures/han/dock.xml", 113, 30, 90);
        Place("structures/han/pagoda.xml", -96, -108, 0);
        foreach (var side in new[] { -1, 1 })
        {
            Place("structures/han/tower_great.xml", side * 34, -100, 0);
            Place("structures/han/wall_long.xml", side * 36, 116, 0);
            Place("structures/han/wall_tower.xml", side * 57, 116, 0);
            Place("structures/han/wall_long.xml", side * 78, 116, 0);
            Place("structures/han/wall_tower.xml", side * 99, 116, 0);
            Place("structures/han/misc_bixie.xml", side * 15, 98, 0);
            Place("structures/han/misc_bixie.xml", side * 17, -22, 0);
            for (var i = 0; i < 9; i++)
            {
                Place("props/structures/han/temple_lantern.xml", side * 8.6f, 86 - (i * 11.5f), side * 90, -0.6f);
            }

            Place("props/structures/han/temple_cauldron.xml", side * 6, -38, 0, 1);
        }

        Place("structures/han/wall_gate.xml", 0, 116, 0);
        foreach (var (x, z, turn) in new[]
                 {
                     (-72, 50, 180), (-72, 74, 180), (-92, 82, 160), (-74, 8, 0), (-94, -8, 20), (-90, -52, 60), (66, 82, 180), (90, 84, 200), (92, -8, -30), (92, -46, -70), (100, -76, -50), (-30, -160, 20),
                     (36, -158, -20)
                 })
        {
            Place("structures/han/house.xml", x, z, turn);
        }
    }

    private void AddRice()
    {
        var water = new ModelMaterial("rice water") { Color = new Vector3(0.1f, 0.13f, 0.1f), Opacity = 0.7f, AlphaMode = AlphaMode.Blend };
        World.Looks[water] = new Look { IsWater = true, HasShadow = false };
        for (var step = 0; step < Terraces; step++)
        {
            var x = -TerraceStart - (step * TerraceWidth) - 10;
            for (var row = -5; row <= 5; row++)
            {
                var z = row * 20.5f;
                World.Props.Add(new Prop(Shapes.Ground("rice", new Vector2(x, z), 19, 2, 10, (_, _) => GetTerrace(step) + 0.16f, (_, _) => Color.White, water), Matrix.Identity));
                // leaves some of the fields open, where the sky shows in the water
                for (var i = 0; i < ((step + row + 12) % 4 == 0 ? 0 : 36); i++)
                {
                    Place("props/flora/grass_field_lush_tall.xml", x - 8 + (i % 6 * 3.2f), z - 8 + (i / 6 * 3.2f), Random.Next(-8, 9), GetTerrace(step) - 1.6f);
                }
            }
        }
    }

    private void AddLake()
    {
        var water = new ModelMaterial("lake") { Color = new Vector3(0.04f, 0.11f, 0.11f), Opacity = 0.85f, AlphaMode = AlphaMode.Blend };
        World.Looks[water] = new Look { IsWater = true, HasShadow = false };
        World.Props.Add(new Prop(Shapes.Ground("water", s_lake, 172, 8, 10, (_, _) => WaterLevel, (_, _) => Color.White, water), Matrix.Identity));
        Place("structures/han/pagoda.xml", s_lake.X, s_lake.Y, -90);
        foreach (var (x, z) in new[] { (-9, 6), (8, -8), (4, 10) })
        {
            Place("flora/trees/cherryblossom.xml", s_lake.X + x, s_lake.Y + z, Random.Next(360));
        }

        Place("structures/han/merchant_ship.xml", 138, 46, 60, WaterLevel);
        Place("structures/han/fishing_ship.xml", 134, -20, 200, WaterLevel);
        AddBoat("structures/han/fishing_ship.xml", 44, 0.045f, 0, 0);
        AddBoat("structures/han/towership.xml", 50, 0.03f, 1.2f, 1.7f);
        for (var i = 0; i < 110; i++)
        {
            var angle = Random.NextSingle() * MathHelper.TwoPi;
            var far = i % 3 == 0 ? 24 + (Random.NextSingle() * 6) : 62 + (Random.NextSingle() * 10);
            var kind = i % 4 == 0 ? "reeds_pond_lush_b" : i % 2 == 0 ? "pond_lillies_large" : "water_lillies";
            var (x, z) = (s_lake.X + (MathF.Cos(angle) * far), s_lake.Y + (MathF.Sin(angle) * far));
            if (Vector2.Distance(new Vector2(x, z), new Vector2(113, 30)) > 24)
            {
                Place($"props/flora/{kind}.xml", x, z, Random.Next(360), WaterLevel + (i % 4 == 0 ? -0.5f : 0.03f));
            }
        }
    }

    private void AddBoat(string actor, float radius, float speed, float start, float depth)
    {
        AddActor(actor, "Idle", time => MeadowWorld.GetWalk(start + (time * speed), radius) * Matrix.CreateTranslation(s_lake.X, WaterLevel - depth + (MathF.Sin(time * 0.7f) * 0.06f), s_lake.Y));
    }

    private void AddPlants()
    {
        foreach (var side in new[] { -1, 1 })
        {
            for (var i = 0; i < 6; i++)
            {
                Place(i % 3 == 1 ? "flora/trees/cherry_small.xml" : "flora/trees/cherryblossom.xml", side * 19, 88 - (i * 16), Random.Next(360));
            }

            Place("flora/trees/pine_black.xml", side * 30, -56, Random.Next(360));
            Place("flora/trees/maple_autumn.xml", side * 40, -14, Random.Next(360));
        }

        foreach (var angle in new[] { 0.3f, 0.9f, 1.6f, 2, 3.7f, 4.1f, 4.9f, 5.6f })
        {
            Place("flora/trees/willow_a.xml", s_lake.X + (MathF.Cos(angle) * 88), s_lake.Y + (MathF.Sin(angle) * 88), Random.Next(360));
        }

        string[] woods = ["pine_black", "pine", "pine", "oak_hungarian", "maple_autumn", "pine_black", "cherryblossom", "bamboo"];
        string[] bamboos = ["bamboo", "bamboo_02", "bamboo_single", "bamboo"];
        string[] low = ["bush_tempe_me_lush", "bush_tempe_sm_lush", "ferns", "flower_bright", "grass_field_flowering_tall"];
        for (var i = 0; i < 2400; i++)
        {
            var angle = Random.NextSingle() * MathHelper.TwoPi;
            var isLow = i % 4 == 0;
            var far = isLow ? 60 + (Random.NextSingle() * 150) : 125 + (MathF.Sqrt(Random.NextSingle()) * 330);
            var (x, z) = (MathF.Cos(angle) * far * 1.2f, (MathF.Sin(angle) * far) - 10);
            var isRice = x < -TerraceStart + 8 && x > -TerraceStart - (Terraces * TerraceWidth) - 8 && MathF.Abs(z) < 122;
            var isTown = MathF.Abs(x) < 58 && z > -60;
            var place = new Vector2(x, z);
            if (isRice || isTown || (MathF.Abs(z - 116) < 14 && MathF.Abs(x) < 118) || (MathF.Abs(x) < 16 && z > 0) || (MathF.Abs(z - 30) < 12 && MathF.Abs(x) < 130) || Vector2.Distance(place, s_lake) < 88
                || World.Props.Exists(prop => prop.Model.Bounds.Max.Y - prop.Model.Bounds.Min.Y > 8 && Vector2.Distance(new Vector2(prop.Place.M41, prop.Place.M43), place) < (isLow ? 5 : far < 200 ? 13 : 6)))
            {
                continue;
            }

            // grows bamboo behind the palace
            var isGrove = z < -100 && MathF.Abs(x) < 130 && Shapes.Noise((x * 0.03f) + 9, z * 0.03f) > 0.45f;
            var kind = isLow ? $"props/flora/{low[Random.Next(low.Length)]}" : $"flora/trees/{(isGrove ? bamboos[Random.Next(bamboos.Length)] : woods[Random.Next(woods.Length)])}";
            Place($"{kind}.xml", x, z, Random.Next(360));
        }
    }

    private void AddPeople()
    {
        for (var row = 0; row < 3; row++)
        {
            for (var i = 0; i < 8; i++)
            {
                var side = i < 4 ? -1 : 1;
                var (x, z) = (side * (7 + (i % 4 * 2.6f)), -40 + (row * 3f));
                AddActor(row == 2 ? "units/han/infantry_halberdman_e.xml" : row == 1 ? "units/han/infantry_swordsman_e.xml" : "units/han/infantry_crossbowman_e.xml", "Idle", _ => Matrix.CreateTranslation(x, 0.14f, z));
            }
        }

        AddActor("units/han/hero_infantry_liu_bang.xml", "Idle", _ => Matrix.CreateTranslation(0, 0.14f, -36));
        foreach (var side in new[] { -1, 1 })
        {
            AddActor("units/han/minister.xml", "Idle", _ => Matrix.CreateRotationY(side * -0.5f) * Matrix.CreateTranslation(side * 2.6f, 0.14f, -37));
            AddActor("units/han/infantry_halberdman_e.xml", "Idle", _ => Matrix.CreateTranslation(side * 6.5f, 0.1f, 104));
        }

        string[] people = ["citizen_female", "citizen_male", "trader", "female_citizen", "minister", "healer"];
        for (var i = 0; i < 26; i++)
        {
            var name = $"units/han/{people[i % people.Length]}.xml";
            var (start, half) = (i * 21.3f, 1.4f + (i % 3 * 1.1f));
            var place = i % 2 == 0 ? Matrix.CreateTranslation(0, 0.1f, 40) : Matrix.CreateRotationY(MathHelper.PiOver2) * Matrix.CreateTranslation(0, 0.1f, 30);
            var length = i % 2 == 0 ? 50 : 90;
            AddActor(name, "Walk", time => NileWorld.GetPath(start + (time * 1.45f), length, half) * place);
        }

        // works in the rice, on the first steps of the hill
        for (var i = 0; i < 7; i++)
        {
            var (step, z, turn) = (i % 3, -70 + (i * 23), i * 1.3f);
            AddActor(i % 2 == 0 ? "units/han/citizen_male.xml" : "units/han/citizen_female.xml", "Idle",
                _ => Matrix.CreateRotationY(turn) * Matrix.CreateTranslation(-TerraceStart - (step * TerraceWidth) - 1.5f, GetTerrace(step) + 0.1f, z));
        }

        (string Name, string Clip, float X, float Z)[] animals =
        [
            ("horse_bay_01", "Idle", 26, 78), ("horse_bay_01", "Idle", 23, 74), ("pig1", "Idle", -100, -20), ("pig1", "Walk", -98, -34), ("piglet", "Idle", -97, -22), ("chicken", "Idle", -92, 20), ("chicken", "Walk", -90, 16),
            ("deer", "Idle", -70, -130), ("deer", "Walk", -60, -140), ("deer", "Idle", 96, -118), ("rabbit1", "Idle", -52, -70), ("tiger", "Walk", 70, -170), ("peacock", "Idle", 30, -52), ("mastiff", "Idle", 6, 70)
        ];
        foreach (var (name, clip, x, z) in animals)
        {
            var turn = Random.NextSingle() * MathHelper.TwoPi;
            AddActor($"fauna/{name}.xml", clip, time => (clip == "Walk" ? MeadowWorld.GetWalk(turn + (time * 0.14f), 5) : Matrix.CreateRotationY(turn)) * Matrix.CreateTranslation(x, GetHeight(x, z) + 0.05f, z));
        }
    }
}
