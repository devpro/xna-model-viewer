using Microsoft.Xna.Framework;
using ModelViewer.Scene;

namespace Showroom.Worlds;

/// <summary>
/// Builds a Roman town with the buildings, the people and the animals of 0 A.D.
/// </summary>
public sealed class ForumWorld : AncientBuilder
{
    private ForumWorld(string root)
        : base(root, new Vector3(0.5f, 0.03f, 0.03f))
    {
    }

    public static World Load(string root)
    {
        var builder = new ForumWorld(root);
        builder.Build();
        return builder.World;
    }

    private void Build()
    {
        AddGround();
        // looks at the square from each side: the great temple at the end, the arch at the entrance
        Place("structures/romans/capitoline.xml", 0, -62, 0);
        Place("structures/romans/triumphal_arch.xml", 0, 48, 0);
        Place("structures/romans/civic_centre.xml", -52, -8, 90);
        Place("structures/romans/sp_pantheon.xml", 56, -22, -90);
        Place("structures/romans/temple_mars.xml", 52, 30, -90);
        Place("structures/romans/market.xml", -46, 36, 90);
        Place("structures/romans/temple_vesta.xml", -28, -52, 0);
        Place("structures/romans/amphitheater_pompeii.xml", 105, -85, 20);
        Place("structures/romans/barracks.xml", -95, -45, 90);
        Place("structures/romans/blacksmith.xml", -85, 40, 60);
        Place("structures/romans/storehouse.xml", -80, 68, 120);
        Place("structures/romans/cult_statue.xml", 0, 0, 180);
        foreach (var (x, z, turn) in new[] { (-30, 80, 0), (-55, 84, 10), (34, 80, 0), (60, 86, -10), (92, 40, -90), (95, 5, -90), (-98, 5, 90), (86, 68, -60), (-112, 70, 60), (120, 40, -90), (30, -98, 180), (-60, -92, 180) })
        {
            Place("structures/romans/house.xml", x, z, turn);
        }

        AddWalls();
        AddPlants();
        AddPeople();
        World.WalkSpeed = 14;
        World.Mood = new Mood
        {
            Sun = Vector3.Normalize(new Vector3(0.62f, 0.42f, 0.55f)),
            SunColor = new Vector3(3.9f, 2.9f, 1.9f),
            Zenith = new Vector3(0.12f, 0.25f, 0.55f),
            Horizon = new Vector3(0.72f, 0.62f, 0.52f),
            Ground = new Vector3(0.2f, 0.16f, 0.1f),
            Fog = new Vector3(0.66f, 0.58f, 0.5f),
            FogDensity = 0.0006f,
            FogHeight = 0.015f,
            Clouds = 0.42f,
            Beams = 0.6f,
            ShadowRange = 260,
            Exposure = 0.44f,
            ShadeRadius = 1.6f,
            Ambient = 0.9f
        };
    }

    private void AddGround()
    {
        var paving = GetGround("italy/paving_rome", 0.75f);
        var grass = GetGround("medit_grass_wild_2", 0.95f);
        var center = Vector2.Zero;
        World.Props.Add(new Prop(Shapes.Ground("land", center, 900, 180, 14, GetHeight, (x, z) => Tone(x, z, 0.75f), grass), Matrix.Identity));
        World.Props.Add(new Prop(Shapes.Ground("square", new Vector2(0, -4), 92, 40, 9, (_, _) => 0.12f, (x, z) => Tone(x, z, 0.85f), paving), Matrix.Identity));
        var road = GetGround("medit_city_pavement", 0.8f);
        World.Props.Add(new Prop(Shapes.Ground("road", new Vector2(0, 92), 100, 20, 9, (_, _) => 0.08f, (x, z) => Tone(x, z, 0.8f), road), Matrix.CreateScale(0.14f, 1, 1)));

        static Color Tone(float x, float z, float least)
        {
            var tone = least + ((1 - least) * Shapes.Noise(x * 0.06f, z * 0.06f));
            return new Color(tone, tone, tone);
        }
    }

    // is flat in the town, with hills all around, which hide the end of the world
    protected override float GetHeight(float x, float z)
    {
        var far = MathF.Max(0, MathF.Sqrt((x * x) + (z * z)) - 170);
        return MathF.Min(far * 0.35f, 60) * (0.35f + Shapes.Noise(x * 0.012f, z * 0.012f)) * MathF.Min(1, far / 60);
    }

    private void AddWalls()
    {
        // closes the town to the north and the sides, as a real one
        for (var i = -3; i <= 3; i++)
        {
            Place(i is -3 or 3 ? "structures/romans/wall_tower.xml" : "structures/romans/wall_long.xml", i * 36, 138, 0);
        }

        Place("structures/romans/scout_tower.xml", 40, 124, 0);
    }

    private void AddPlants()
    {
        for (var i = -5; i <= 5; i++)
        {
            foreach (var side in new[] { -1, 1 })
            {
                if (Math.Abs(i) > 1)
                {
                    Place("flora/trees/mediterranean_cypress_tall.xml", side * 12, 58 + ((i + 5) * 7), i * 40);
                }

                if (i % 2 == 0)
                {
                    Place("props/flora/bush_hedge.xml", side * 25, -44 + ((i + 5) * 8), 90);
                    Place("flora/trees/lavender_bush_01.xml", side * 22, -40 + ((i + 5) * 8), i * 60);
                }
            }
        }

        string[] trees = ["flora/trees/pine_maritime.xml", "flora/trees/olive.xml", "flora/trees/mediterranean_cypress.xml", "flora/trees/aleppo_pine.xml", "props/flora/bush_medit_me_lush.xml", "flora/trees/poplar_lombardy.xml"];
        for (var i = 0; i < 460; i++)
        {
            var angle = Random.NextSingle() * MathHelper.TwoPi;
            var far = 105 + (MathF.Sqrt(Random.NextSingle()) * 190);
            var (x, z) = (MathF.Cos(angle) * far, MathF.Sin(angle) * far);
            // keeps the houses, the walls and the road free
            if ((MathF.Abs(x) > 14 || z < 0) && MathF.Abs(z - 138) > 10 && !World.Props.Exists(prop => prop.Model.Bounds.Max.Y > 4 && Vector2.Distance(new Vector2(prop.Place.M41, prop.Place.M43), new Vector2(x, z)) < 13))
            {
                Place(trees[Random.Next(trees.Length)], x, z, Random.Next(360));
            }
        }
    }

    private void AddPeople()
    {
        for (var row = 0; row < 3; row++)
        {
            for (var i = 0; i < 6; i++)
            {
                var (x, z) = (-6.5f + (i * 2.6f), 22 + (row * 3));
                AddActor(row == 0 ? "units/romans/infantry_swordsman_e.xml" : "units/romans/infantry_spearman_e.xml", "Idle", _ => Matrix.CreateRotationY(MathF.PI) * Matrix.CreateTranslation(x, 0.12f, z));
            }
        }

        AddActor("units/romans/hero_infantry_swordsman_maximus.xml", "Idle", _ => Matrix.CreateTranslation(0, 0.12f, 16));
        // is a duel, with the two men face to face
        AddActor("units/romans/infantry_gladiator_swordsman.xml", "attack_melee", _ => Matrix.CreateRotationY(MathHelper.PiOver2) * Matrix.CreateTranslation(18, 0.12f, 6));
        AddActor("units/romans/infantry_swordsman_a.xml", "attack_melee", _ => Matrix.CreateRotationY(-MathHelper.PiOver2) * Matrix.CreateTranslation(20.6f, 0.12f, 6));
        string[] people = ["female_citizen", "citizen_male", "trader", "healer", "citizen_female"];
        for (var i = 0; i < 10; i++)
        {
            var (radius, phase) = (19 + (i % 4 * 3.2f), i * 0.67f);
            var sign = i % 2 == 0 ? 1 : -1;
            AddActor($"units/romans/{people[i % people.Length]}.xml", "Walk",
                time => MeadowWorld.GetWalk(phase + (sign * time * 1.55f / radius), radius) * (sign > 0 ? Matrix.Identity : Matrix.Identity) * Matrix.CreateTranslation(0, 0.12f, -6), sign < 0);
        }

        (string Name, string Clip, float X, float Z)[] animals =
            [("horse", "Idle", -26, 14), ("horse", "Idle", -28, 18), ("sheep1", "Idle", -70, 20), ("sheep1", "Walk", -72, 23), ("goat", "Idle", -68, 25), ("chicken", "Idle", -31, 26), ("chicken", "Walk", -30, 28),
             ("mastiff", "Idle", 3, 17), ("lion", "Idle", 78, -52), ("elephant_african_bush", "Walk", 84, -30), ("peacock", "Idle", 14, -30)];
        foreach (var (name, clip, x, z) in animals)
        {
            var turn = Random.NextSingle() * MathHelper.TwoPi;
            AddActor($"fauna/{name}.xml", clip, time => clip == "Walk" ? MeadowWorld.GetWalk(turn + (time * 0.18f), 4) * Matrix.CreateTranslation(x, 0.05f, z) : Matrix.CreateRotationY(turn) * Matrix.CreateTranslation(x, 0.05f, z));
        }
    }
}
