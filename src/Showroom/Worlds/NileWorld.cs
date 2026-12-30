using Microsoft.Xna.Framework;
using ModelViewer.Scene;

namespace Showroom.Worlds;

/// <summary>
/// Builds a town on the Nile with the buildings of the Ptolemies, and the pyramids of Kush in the desert behind it.
/// </summary>
public sealed class NileWorld : AncientBuilder
{
    private const float WaterLevel = -1.2f;

    private NileWorld(string root)
        : base(root, new Vector3(0.03f, 0.12f, 0.42f))
    {
    }

    public static World Load(string root)
    {
        var builder = new NileWorld(root);
        builder.Build();
        return builder.World;
    }

    private void Build()
    {
        AddGround();
        AddTown();
        AddDesert();
        AddRiver();
        AddPlants();
        AddPeople();
        World.WalkSpeed = 14;
        World.Mood = new Mood
        {
            Sun = Vector3.Normalize(new Vector3(-0.72f, 0.4f, 0.5f)),
            SunColor = new Vector3(4.3f, 3, 1.8f),
            Zenith = new Vector3(0.13f, 0.27f, 0.55f),
            Horizon = new Vector3(0.78f, 0.64f, 0.52f),
            Ground = new Vector3(0.34f, 0.25f, 0.15f),
            Fog = new Vector3(0.82f, 0.64f, 0.46f),
            FogDensity = 0.0006f,
            FogHeight = 0.012f,
            Clouds = 0.25f,
            Beams = 0.6f,
            ShadowRange = 280,
            Exposure = 0.44f,
            ShadeRadius = 1.6f,
            Ambient = 0.9f,
            Saturation = 1.18f
        };
    }

    // bends far from the town only, so that the quay is straight
    private static float GetRiver(float x) => 95 + (30 * MathF.Sin(MathF.Max(0, MathF.Abs(x) - 150) * 0.011f));

    /// <summary>
    /// Gives the bed of the river, the flat land of the town and the dunes around it.
    /// </summary>
    protected override float GetHeight(float x, float z)
    {
        var shore = MathF.Abs(z - GetRiver(x)) - 44;
        var bank = Math.Clamp(shore / 14, 0, 1);
        var far = MathF.Max(0, MathF.Sqrt((x * x * 0.5f) + ((z + 60) * (z + 60))) - 215);
        var dunes = MathF.Min(far * 0.3f, 55) * (0.25f + Shapes.Noise(x * 0.009f, z * 0.013f)) * MathF.Min(1, far / 70) * Math.Clamp(shore / 160, 0, 1);
        return MathHelper.Lerp(-6, dunes, MathHelper.SmoothStep(0, 1, bank));
    }

    private void AddGround()
    {
        var sand = GetGround("sahara/sand_02", 0.95f);
        World.Props.Add(new Prop(Shapes.Ground("land", Vector2.Zero, 1300, 360, 13, GetHeight, GetTone, sand), Matrix.Identity));
        var paving = GetGround("desert_city_tile_plaza", 0.7f);
        Pave("avenue", paving, 24, 0, 0, -66, 1);
        Pave("quay", paving, 24, -3, 3, 28, 0);
        Pave("square", paving, 24, -2, 2, -42, 0);
        var field = GetGround("sahara/farmland_01", 0.95f);
        foreach (var (x, z) in new[] { (-190, 8), (-226, 8), (-190, -28), (-226, -28), (190, 8), (226, 8) })
        {
            World.Props.Add(new Prop(Shapes.Ground("field", new Vector2(x, z), 32, 4, 10, (_, _) => 0.1f, (_, _) => Color.White, field), Matrix.Identity));
        }

        void Pave(string name, ModelMaterial material, float size, int from, int to, float z, int rows)
        {
            for (var column = from; column <= to; column++)
            {
                for (var row = 0; row <= rows * 3; row++)
                {
                    World.Props.Add(new Prop(Shapes.Ground(name, new Vector2(column * size, z + (row * size)), size, 8, 9, (_, _) => 0.12f, (x, y) => GetGrey(x, y, 0.8f), material), Matrix.Identity));
                }
            }
        }
    }

    // is green where the river gives water, and pale in the desert
    private static Color GetTone(float x, float z)
    {
        var tone = 0.78f + (0.22f * Shapes.Noise(x * 0.04f, z * 0.04f));
        var wet = Math.Clamp(1.25f - ((MathF.Abs(z - GetRiver(x)) - 44) / 60) - (Shapes.Noise(x * 0.03f, z * 0.03f) * 0.7f), 0, 1);
        return new Color(Vector3.Lerp(new Vector3(tone, tone, tone), new Vector3(0.42f, 0.5f, 0.26f), wet * 0.8f));
    }

    private static Color GetGrey(float x, float z, float least)
    {
        var tone = least + ((1 - least) * Shapes.Noise(x * 0.06f, z * 0.06f));
        return new Color(tone, tone, tone);
    }

    private void AddTown()
    {
        Place("structures/ptolemies/wonder.xml", 0, -112, 0);
        Place("structures/ptolemies/library.xml", -76, -42, 90);
        Place("structures/kushites/temple_amun.xml", 80, -42, -90);
        Place("structures/ptolemies/civic_centre.xml", -46, 4, 90);
        Place("structures/ptolemies/market.xml", 40, 4, -90);
        Place("structures/ptolemies/temple.xml", 42, -88, 0);
        Place("structures/ptolemies/temple_2.xml", -52, -98, 0);
        Place("structures/ptolemies/kiosk.xml", 76, 6, 0);
        Place("structures/ptolemies/fortress.xml", 132, -70, 0);
        Place("structures/ptolemies/barracks.xml", 128, -28, -90);
        Place("structures/ptolemies/blacksmith.xml", -118, 18, 90);
        Place("structures/ptolemies/storehouse.xml", -98, 20, 0);
        Place("structures/ptolemies/farmstead.xml", -160, 6, 90);
        Place("structures/ptolemies/dock.xml", -72, 54, 0);
        Place("structures/ptolemies/dock.xml", 74, 54, 0);
        foreach (var (x, z, turn) in new[]
                 {
                     (-112, -14, 90), (-114, -34, 80), (-112, -56, 90), (-128, -72, 60), (-98, -84, 20), (-134, -4, 90), (-136, -44, 100), (108, 12, 0), (126, 10, 10), (146, 14, -10), (104, -88, -30), (98, -112, 0),
                     (150, -4, -90), (78, -122, 10), (-104, -112, 30), (-84, -132, 0), (164, -44, -80)
                 })
        {
            Place(Random.Next(4) == 0 ? "structures/kushites/house.xml" : "structures/ptolemies/house.xml", x, z, turn);
        }

        foreach (var side in new[] { -1, 1 })
        {
            for (var i = 0; i < 11; i++)
            {
                Place("props/special/eyecandy/statues_ptol.xml", side * 7.5f, 24 - (i * 8), side * -90, 1.6f, i % 3 == 2 ? "statue_dog" : "statue_sphynx");
            }

            Place("props/special/eyecandy/obelisk.xml", side * 9, 33, 0);
            Place("props/special/eyecandy/obelisk_b.xml", side * 13, -72, 0);
            Place("structures/ptolemies/statue_isis.xml", side * 24, -70, 0);
            Place("props/special/eyecandy/statues_ptol.xml", side * 7.5f, -68, 0, 1.6f, "sit_male");
            Place("props/structures/kushites/statue_ram.xml", 52, -42 + (side * 9), -90);
            Place("props/structures/kushites/statue_lion.xml", 52, -42 + (side * 15), -90);
        }

        foreach (var (name, x, z, turn) in new[]
                 {
                     ("big", 20, 24, 180), ("med", 38, 26, 180), ("small_a", 50, 25, 170), ("small_b", 58, 27, 190), ("med", -22, 25, 180), ("small_b", -36, 26, 185), ("small_a", 21, 10, -90), ("small_b", 21, 2, -90)
                 })
        {
            Place($"structures/ptolemies/stall_{name}.xml", x, z, turn);
        }

        foreach (var (name, x, z) in new[] { ("amphorae", 30, 34), ("produce_bins", 46, 34), ("amphorae", -52, 34), ("produce_bins", -30, 35), ("blocks_sandstone_pile_a", -60, 32), ("well_1_c", -26, -30), ("amphorae", 84, 34) })
        {
            Place($"props/special/eyecandy/{name}.xml", x, z, Random.Next(360));
        }
    }

    private void AddDesert()
    {
        // stands in rows that are not straight, as the royal tombs of Meroe do
        for (var i = 0; i < 17; i++)
        {
            var (x, z) = (-150 + (i % 9 * 27) + (i / 9 * 14) + Random.Next(-5, 6), -190 - (i / 9 * 38) - Random.Next(0, 14));
            Place(i % 3 == 0 ? "structures/kushites/pyramid_small.xml" : "structures/kushites/pyramid_large.xml", x, z, Random.Next(-6, 7));
        }

        Place("structures/kushites/wonder.xml", 145, -165, -20);
        Place("structures/kushites/shrine.xml", 92, -160, 0);
    }

    private void AddRiver()
    {
        var water = new ModelMaterial("nile") { Color = new Vector3(0.05f, 0.13f, 0.11f), Opacity = 0.82f, AlphaMode = AlphaMode.Blend };
        World.Looks[water] = new Look { IsWater = true, HasShadow = false };
        World.Props.Add(new Prop(Shapes.Ground("water", new Vector2(0, 95), 1300, 12, 10, (_, _) => WaterLevel, (_, _) => Color.White, water), Matrix.Identity));
        // stands on a rock of its own
        Place("structures/ptolemies/lighthouse.xml", 128, 52, 0);
        Place("structures/ptolemies/quinquereme.xml", 24, 70, 80, WaterLevel);
        Place("structures/ptolemies/merchant_ship.xml", -104, 66, 70, WaterLevel);
        Place("structures/ptolemies/fishing_boat.xml", -20, 56, 100, WaterLevel);
        Place("structures/ptolemies/fishing_boat.xml", -32, 60, 130, WaterLevel);
        AddShip("structures/ptolemies/merchant_ship.xml", 98, 2.6f, 0);
        AddShip("structures/ptolemies/trireme.xml", 112, -3.4f, 180);
        AddShip("structures/ptolemies/fishing_boat.xml", 84, 1.2f, 210);
    }

    // sails along the river, and comes back at the other end, far in the haze
    private void AddShip(string actor, float z, float speed, float start)
    {
        AddActor(actor, "Idle", time =>
        {
            var x = (((start + (time * speed) + 420) % 840) + 840) % 840 - 420;
            var roll = Matrix.CreateRotationZ(MathF.Sin(time * 0.9f) * 0.02f);
            return roll * Matrix.CreateRotationY(speed > 0 ? MathHelper.PiOver2 : -MathHelper.PiOver2) * Matrix.CreateTranslation(x, WaterLevel + (MathF.Sin(time * 0.7f) * 0.08f), z + GetRiver(x) - 95);
        });
    }

    private void AddPlants()
    {
        for (var i = 0; i < 10; i++)
        {
            foreach (var side in new[] { -1, 1 })
            {
                Place("flora/trees/palm_date_new_fruit.xml", side * 13.5f, 20 - (i * 9), Random.Next(360));
            }
        }

        string[] palms = ["palm_date_new", "palm_date_new_2", "palm_date_new_3", "palm_date_new_4", "palm_date_new_fruit", "palm_doum", "palm_senegal_date", "tamarix", "fig"];
        string[] reeds = ["papyrus", "reeds_giant", "cattails", "reeds_pond_lush_a", "papyrus"];
        string[] dry = ["bush_desert_a", "bush_desert_dry_a", "plant_desert_a"];
        for (var i = 0; i < 1900; i++)
        {
            var x = (Random.NextSingle() - 0.5f) * 760;
            var side = Random.Next(2) == 0 ? -1 : 1;
            var isTown = side < 0 && MathF.Abs(x) < 92;
            var (kind, far) = (i % 10) switch
            {
                < 5 => ($"props/flora/{reeds[Random.Next(reeds.Length)]}.xml", 52 + (Random.NextSingle() * 5)),
                < 8 => (i % 10 == 5 ? $"flora/trees/{palms[Random.Next(palms.Length)]}.xml" : "props/flora/grass_field_lush_tall.xml", 60 + (Random.NextSingle() * Random.NextSingle() * 90)),
                8 => ($"props/flora/{dry[Random.Next(dry.Length)]}.xml", 90 + (Random.NextSingle() * 240)),
                _ => ("props/flora/water_lillies.xml", 44 + (Random.NextSingle() * 5))
            };
            var z = GetRiver(x) + (side * far);
            if (isTown && z > -140)
            {
                continue;
            }

            // keeps the buildings and the fields free
            var place = new Vector2(x, z);
            var isTree = i % 10 == 5;
            if (i % 10 >= 5 && World.Props.Exists(prop => prop.Model.Bounds.Max.Y - prop.Model.Bounds.Min.Y > 7 && Vector2.Distance(new Vector2(prop.Place.M41, prop.Place.M43), place) < (isTree ? 12 : 9)))
            {
                continue;
            }

            Place(kind, x, z, Random.Next(360), kind.Contains("lillies", StringComparison.Ordinal) ? WaterLevel + 0.03f : null);
        }
    }

    private void AddPeople()
    {
        for (var row = 0; row < 2; row++)
        {
            for (var i = 0; i < 8; i++)
            {
                var (x, z) = ((row == 0 ? -1 : 1) * 4.6f, -34 - (i * 3.2f));
                var turn = row == 0 ? MathHelper.PiOver2 : -MathHelper.PiOver2;
                AddActor(i % 2 == 0 ? "units/ptolemies/infantry_pikeman_e.xml" : "units/ptolemies/infantry_swordsman_e.xml", "Idle", _ => Matrix.CreateRotationY(turn) * Matrix.CreateTranslation(x, 0.12f, z));
            }
        }

        AddActor("units/ptolemies/hero_infantry_archer_cleopatra.xml", "Idle", _ => Matrix.CreateTranslation(0, 0.12f, -30));
        string[] people =
        [
            "ptolemies/citizen_female", "ptolemies/citizen_male", "kushites/trader", "ptolemies/female_citizen", "kushites/citizen_male", "ptolemies/healer", "kushites/citizen_female", "kushites/healer"
        ];
        for (var i = 0; i < 26; i++)
        {
            var name = $"units/{people[i % people.Length]}.xml";
            var (start, half) = (i * 23.7f, 1.4f + (i % 3 * 0.9f));
            if (i % 2 == 0)
            {
                AddActor(name, "Walk", time => GetPath(start + (time * 1.5f), 46, half) * Matrix.CreateTranslation(0, 0.12f, -8));
            }
            else
            {
                AddActor(name, "Walk", time => GetPath(start + (time * 1.5f), 62, half) * Matrix.CreateRotationY(MathHelper.PiOver2) * Matrix.CreateTranslation(0, 0.12f, 34));
            }
        }

        for (var i = 0; i < 5; i++)
        {
            var start = i * 7.5f;
            AddActor(i == 0 ? "units/ptolemies/camel_archer_b_m.xml" : "fauna/camel.xml", "Walk",
                time => GetPath(start + (time * 1.3f), 90, 14) * Matrix.CreateRotationY(MathHelper.PiOver2) * Matrix.CreateTranslation(10, 0.05f, -152));
        }

        (string Name, string Clip, float X, float Z)[] animals =
        [
            ("crocodile", "Idle", -14, 146), ("crocodile", "Idle", -4, 149), ("crocodile", "Walk", 30, 150), ("hippopotamus", "Idle", 52, 144), ("hippopotamus", "Idle", 58, 147), ("hippopotamus", "Idle", 60, 141),
            ("donkey", "Idle", 30, 28), ("donkey", "Idle", -44, 30), ("cow", "Idle", -172, 4), ("sanga_cattle", "Idle", -176, -12), ("sanga_cattle", "Walk", -172, -34), ("goat", "Idle", -122, 2),
            ("chicken", "Idle", 26, 18), ("gazelle", "Idle", 60, -150), ("gazelle", "Idle", 66, -146), ("giraffe_adult", "Idle", 60, 175), ("giraffe_adult", "Walk", 74, 182), ("elephant_african_bush", "Walk", -70, 178)
        ];
        foreach (var (name, clip, x, z) in animals)
        {
            var turn = Random.NextSingle() * MathHelper.TwoPi;
            var height = MathF.Max(GetHeight(x, z), WaterLevel - 0.9f) + 0.05f;
            AddActor($"fauna/{name}.xml", clip, time => (clip == "Walk" ? MeadowWorld.GetWalk(turn + (time * 0.12f), 5) : Matrix.CreateRotationY(turn)) * Matrix.CreateTranslation(x, height, z));
        }
    }

    /// <summary>
    /// Walks to one end, turns in a half circle, and comes back on the other side.
    /// </summary>
    public static Matrix GetPath(float walked, float half, float radius)
    {
        var turn = MathF.PI * radius;
        var at = walked % ((4 * half) + (2 * turn));
        var isBack = at >= (2 * half) + turn;
        at -= isBack ? (2 * half) + turn : 0;
        var angle = MathF.Max(0, at - (2 * half)) / radius;
        var place = new Vector3(radius * MathF.Cos(angle), 0, MathF.Min(at, 2 * half) - half + (radius * MathF.Sin(angle)));
        return Matrix.CreateRotationY(-angle) * Matrix.CreateTranslation(place) * Matrix.CreateRotationY(isBack ? MathF.PI : 0);
    }
}
