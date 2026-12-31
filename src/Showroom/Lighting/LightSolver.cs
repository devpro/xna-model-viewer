using Microsoft.Xna.Framework;
using ModelViewer.Drawing;
using ModelViewer.Scene;
using Showroom.Loading;
using Numerics = System.Numerics;

namespace Showroom.Lighting;

/// <summary>
/// The light on both sides of each sample of a scene, then what is seen from its middle.
/// </summary>
public sealed record SolvedLight(Vector3[] Front, Vector3[] Back, Panorama Around)
{
    /// <summary>
    /// Gets how far each side of a sample sees, from 0 for one that is hidden under something.
    /// </summary>
    public required (float[] Front, float[] Back) Open { get; init; }

    /// <summary>
    /// Gets if the sun reaches the side of a sample that is turned to it.
    /// </summary>
    public required bool[] Sun { get; init; }
}

/// <summary>
/// Follows the light of a scene from wall to wall, and keeps it on the corners of its triangles.
/// The direct light of the sun is left out, because the renderer draws it with sharper shadows.
/// </summary>
public sealed class LightSolver
{
    // are the rays for each sample: to the lamps, then all around in each round
    private const int LampRays = 192;
    private const int SkyRays = 384;

    // keeps the small and dense shapes from taking most of the time
    private const int MostInCell = 12;

    // doubles the cells of the leaves this many times
    private const int RoughLevels = 3;

    // lets the light go from wall to wall once more in each round. The last one is the one that is seen
    private static readonly int[] s_rounds = [24, 32, 256];

    private static readonly float[] s_linear = [.. Enumerable.Range(0, 256).Select(i => MathF.Pow(i / 255f, 2.2f))];

    private readonly PbrtScene _scene;
    private readonly Vector3 _center;
    private readonly float _detail;
    private readonly ModelPart[] _parts;
    private readonly int[] _firsts;
    private readonly int[] _sampleOfVertex;
    private readonly List<Sample> _samples = [];
    // tells how far each side of a sample sees, from 0 for one that is hidden under something
    private float[] _openFront = [];
    private float[] _openBack = [];
    private readonly Dictionary<(int Level, int X, int Y, int Z), List<int>> _cells = [];

    /// <param name="scene">The scene to light.</param>
    /// <param name="detail">How far two samples are from each other near the center.</param>
    /// <param name="center">The place that has the finest light, and the one that the reflections are seen from.</param>
    public LightSolver(PbrtScene scene, float detail, Vector3 center)
    {
        (_scene, _detail, _center) = (scene, detail, center);
        _parts = [.. scene.Model.Parts.AsParallel().AsOrdered().Select(part => Split(part, GetDetail))];
        _firsts = new int[_parts.Length];
        for (var i = 1; i < _parts.Length; i++)
        {
            _firsts[i] = _firsts[i - 1] + _parts[i - 1].Vertices.Length;
        }

        _sampleOfVertex = new int[_parts.Length == 0 ? 0 : _firsts[^1] + _parts[^1].Vertices.Length];
        PlaceSamples();
    }

    // stands for all the corners that are close to each other and look the same way
    private readonly record struct Sample(Vector3 Position, Vector3 Normal, int Level);

    private readonly record struct Emitter(Vector3 A, Vector3 One, Vector3 Two, Vector3 Normal, Vector3 Tint, float Sum);

    public int SampleCount => _samples.Count;

    /// <summary>
    /// Cuts the triangles until their sides are short enough to hold the changes of the light.
    /// A side is cut by its own length only, so that two neighbors always agree and leave no hole.
    /// </summary>
    public static ModelPart Split(ModelPart part, Func<Vector3, float> getDetail)
    {
        var vertices = new List<ModelVertex>(part.Vertices);
        var middles = new Dictionary<(int, int), int>();
        var indices = new List<int>(part.Indices.Length);
        var work = new Stack<(int A, int B, int C)>();
        for (var i = 0; i + 2 < part.Indices.Length; i += 3)
        {
            work.Push((part.Indices[i], part.Indices[i + 1], part.Indices[i + 2]));
            while (work.TryPop(out var triangle))
            {
                var (a, b, c) = triangle;
                var (ab, bc, ca) = (Cut(a, b), Cut(b, c), Cut(c, a));
                // turns the triangle so that the cut sides come first
                if ((ab < 0 && (bc >= 0 || ca >= 0)) || (ab >= 0 && bc < 0 && ca >= 0))
                {
                    (a, b, c, ab, bc, ca) = ab < 0 && bc >= 0 ? (b, c, a, bc, ca, ab) : (c, a, b, ca, ab, bc);
                }

                if (ab < 0)
                {
                    indices.AddRange([a, b, c]);
                }
                else if (bc < 0)
                {
                    work.Push((a, ab, c));
                    work.Push((ab, b, c));
                }
                else if (ca < 0)
                {
                    work.Push((ab, b, bc));
                    work.Push((a, ab, bc));
                    work.Push((a, bc, c));
                }
                else
                {
                    work.Push((a, ab, ca));
                    work.Push((ab, b, bc));
                    work.Push((ca, bc, c));
                    work.Push((ab, bc, ca));
                }
            }
        }

        return part with { Vertices = [.. vertices], Indices = [.. indices] };

        int Cut(int one, int two)
        {
            var key = one < two ? (one, two) : (two, one);
            if (middles.TryGetValue(key, out var middle))
            {
                return middle;
            }

            var (from, to) = (vertices[key.Item1], vertices[key.Item2]);
            var place = (from.Position + to.Position) / 2;
            middle = -1;
            if (Vector3.Distance(from.Position, to.Position) > getDetail(place) * 1.5f)
            {
                middle = vertices.Count;
                var normal = from.Normal + to.Normal;
                vertices.Add(new ModelVertex(place, normal.LengthSquared() > 0.0001f ? Vector3.Normalize(normal) : from.Normal, from.Color, (from.TextureCoordinate + to.TextureCoordinate) / 2));
            }

            middles[key] = middle;
            return middle;
        }
    }

    /// <summary>
    /// Follows the light, which takes a minute with all the cores of the computer, and stops when it is not wanted any more.
    /// </summary>
    public SolvedLight Solve(CancellationToken stop = default)
    {
        var options = new ParallelOptions { CancellationToken = stop };
        var corners = new List<int>();
        var materials = new List<ModelMaterial>();
        for (var i = 0; i < _parts.Length; i++)
        {
            // lets the light through the glass
            if (_parts[i].Material.Transmission > 0)
            {
                continue;
            }

            corners.AddRange(_parts[i].Indices.Select(index => index + _firsts[i]));
            materials.AddRange(Enumerable.Repeat(_parts[i].Material, _parts[i].Indices.Length / 3));
        }

        var vertices = _parts.SelectMany(part => part.Vertices).ToArray();
        var tree = new RayTree([.. corners.Select(corner => ToNumerics(vertices[corner].Position))]);
        var images = new Dictionary<ModelImage, DecodedImage>(ReferenceEqualityComparer.Instance);
        var files = materials.Distinct<ModelMaterial>(ReferenceEqualityComparer.Instance).Select(material => material.BaseMap).OfType<ModelImage>().Distinct<ModelImage>(ReferenceEqualityComparer.Instance);
        foreach (var (image, decoded) in files.AsParallel().Select(image => (image, TextureLoader.Decode(image))).ToList())
        {
            images[image] = decoded;
        }

        var emitters = FindEmitters();
        var power = emitters.Count > 0 ? emitters[^1].Sum : 0;
        // looks for the bright parts of a sky with an image, because rays that go anywhere seldom meet them
        var sky = _scene.Sky is { Size: > 1 } picture ? picture : null;
        var skySums = sky is null ? [] : new double[sky.Pixels.Length];
        for (var i = 0; i < skySums.Length; i++)
        {
            skySums[i] = (i > 0 ? skySums[i - 1] : 0) + GetLargest(sky!.Pixels[i]);
        }

        var hasHoles = materials.Any(material => material.AlphaMode == AlphaMode.Cutout);
        Func<int, float, float, bool>? isSolid = hasHoles ? IsSolid : null;

        var count = _samples.Count;
        var (lampFront, lampBack, sunFront, sunBack) = (new Vector3[count], new Vector3[count], new Vector3[count], new Vector3[count]);
        Parallel.For(0, count, options, i =>
        {
            (lampFront[i], sunFront[i]) = GetDirect(i, 1);
            (lampBack[i], sunBack[i]) = GetDirect(i, -1);
        });

        var turned = new bool[materials.Count];
        Parallel.For(0, turned.Length, options, i =>
        {
            var (a, b, c) = (vertices[corners[i * 3]], vertices[corners[(i * 3) + 1]], vertices[corners[(i * 3) + 2]]);
            turned[i] = Vector3.Dot(Vector3.Cross(b.Position - a.Position, c.Position - a.Position), a.Normal + b.Normal + c.Normal) < 0;
        });
        (_openFront, _openBack) = (new float[count], new float[count]);
        var (seenFront, seenBack) = (new Vector3[materials.Count], new Vector3[materials.Count]);
        Vector3[] front = [.. lampFront.Zip(sunFront, (lamp, sun) => lamp + sun)], back = [.. lampBack.Zip(sunBack, (lamp, sun) => lamp + sun)];
        for (var round = 0; round < s_rounds.Length; round++)
        {
            var rays = s_rounds[round];
            // keeps one color for each side of a triangle, because a ray that reads it only once is twice as fast
            Parallel.For(0, materials.Count, options, i =>
            {
                var hit = new RayHit(i, 0, 1 / 3f, 1 / 3f, true);
                (seenFront[i], seenBack[i]) = (GetSeen(hit, true, false), GetSeen(hit, false, false));
            });
            var (nextFront, nextBack) = (new Vector3[count], new Vector3[count]);
            Parallel.For(0, count, options, i =>
            {
                // leaves out the sides that got nothing before, such as the inside of a table
                (nextFront[i], _openFront[i]) = round > 0 && front[i] == Vector3.Zero ? (Vector3.Zero, _openFront[i]) : Gather(i, 1, rays);
                (nextBack[i], _openBack[i]) = round > 0 && back[i] == Vector3.Zero ? (Vector3.Zero, _openBack[i]) : Gather(i, -1, rays);
            });
            if (round == s_rounds.Length - 1)
            {
                (nextFront, nextBack) = Smooth(nextFront, nextBack, 3, 2.4f);
                (lampFront, lampBack) = Smooth(lampFront, lampBack, 2, 1.4f);
                (front, back) = (new Vector3[count], new Vector3[count]);
                Parallel.For(0, count, options, i => (front[i], back[i]) = (nextFront[i] + lampFront[i] + sunFront[i], nextBack[i] + lampBack[i] + sunBack[i]));
                // looks around before the sun is taken out, because the reflections show it too
                var around = LookAround();
                return new SolvedLight([.. nextFront.Zip(lampFront, (one, two) => one + two)], [.. nextBack.Zip(lampBack, (one, two) => one + two)], around) 
                {
                    Open = (_openFront, _openBack),
                    Sun = [.. sunFront.Zip(sunBack, (one, two) => one != Vector3.Zero || two != Vector3.Zero)]
                };
            }

            Parallel.For(0, count, options, i =>
            {
                nextFront[i] += lampFront[i] + sunFront[i];
                nextBack[i] += lampBack[i] + sunBack[i];
            });
            (front, back) = (nextFront, nextBack);
        }

        throw new InvalidOperationException("The light needs one round.");

        (Vector3 Lamp, Vector3 Sun) GetDirect(int index, int side)
        {
            var sample = _samples[index];
            var normal = sample.Normal * side;
            var from = sample.Position + (normal * GetLift(sample));
            var sun = Vector3.Zero;
            foreach (var (direction, color) in _scene.Suns)
            {
                var facing = Vector3.Dot(direction, normal);
                if (facing > 0 && !tree.Find(ToNumerics(from), ToNumerics(direction), float.MaxValue, isSolid, true).IsThere)
                {
                    sun += color * facing / MathF.PI;
                }
            }

            var lamp = Vector3.Zero;
            var start = GetChance(index, side);
            for (var i = 0; i < SkyRays && sky is not null; i++)
            {
                var pick = GetPart(start.Z + (i * 0.6180340f)) * skySums[^1];
                var pixel = Array.BinarySearch(skySums, pick);
                pixel = Math.Min(pixel < 0 ? ~pixel : pixel, skySums.Length - 1);
                var place = new Vector2((pixel % sky.Size) + GetPart(start.X + (i * 0.7548777f)), (pixel / sky.Size) + GetPart(start.Y + (i * 0.5698403f))) / sky.Size;
                var direction = sky.GetDirection(place);
                var facing = Vector3.Dot(direction, normal);
                var color = sky.Pixels[pixel];
                if (facing > 0 && GetLargest(color) > 0 && !tree.Find(ToNumerics(from), ToNumerics(direction), float.MaxValue, isSolid, true).IsThere)
                {
                    // divides by the chance of the pixel, which sees one part of the whole sphere
                    lamp += color * sky.Scale * ((float)LampRays / SkyRays) * (facing * (float)(skySums[^1] / skySums.Length) * 4 * MathF.PI / GetLargest(color));
                }
            }

            if (emitters.Count == 0)
            {
                return (lamp / (LampRays * MathF.PI), sun);
            }

            for (var i = 0; i < LampRays; i++)
            {
                var (one, two) = (GetPart(start.X + (i * 0.7548777f)), GetPart(start.Y + (i * 0.5698403f)));
                var pick = GetPart(start.Z + (i * 0.6180340f)) * power;
                var (low, high) = (0, emitters.Count - 1);
                while (low < high)
                {
                    var middle = (low + high) / 2;
                    (low, high) = emitters[middle].Sum <= pick ? (middle + 1, high) : (low, middle);
                }

                var emitter = emitters[low];
                (one, two) = one + two > 1 ? (1 - one, 1 - two) : (one, two);
                var to = emitter.A + (emitter.One * one) + (emitter.Two * two) - from;
                var far = to.Length();
                if (far <= 0)
                {
                    continue;
                }

                var direction = to / far;
                var facing = Vector3.Dot(direction, normal) * -Vector3.Dot(direction, emitter.Normal);
                if (Vector3.Dot(direction, normal) <= 0 || facing <= 0 || tree.Find(ToNumerics(from), ToNumerics(direction), far * 0.998f, isSolid, true).IsThere)
                {
                    continue;
                }

                // stops the light from growing without end where a lamp touches a wall
                lamp += emitter.Tint * (power * facing / MathF.Max(far * far, _detail * _detail));
            }

            return (lamp / (LampRays * MathF.PI), sun);
        }

        (Vector3 Light, float Open) Gather(int index, int side, int rays)
        {
            var sample = _samples[index];
            var normal = sample.Normal * side;
            var from = sample.Position + (normal * GetLift(sample));
            var across = Vector3.Normalize(Vector3.Cross(normal, MathF.Abs(normal.Y) < 0.9f ? Vector3.Up : Vector3.Right));
            var along = Vector3.Cross(normal, across);
            var start = GetChance(index, side);
            var (sum, open, near) = (Vector3.Zero, 0f, GetSize(sample.Level) * 2);
            for (var i = 0; i < rays; i++)
            {
                // spreads the rays evenly, with more of them where they count more
                var (one, two) = (GetPart(start.X + (i * 0.7548777f)), GetPart(start.Y + (i * 0.5698403f)));
                var radius = MathF.Sqrt(one);
                var (sin, cos) = MathF.SinCos(two * MathF.Tau);
                var direction = (across * (cos * radius)) + (along * (sin * radius)) + (normal * MathF.Sqrt(1 - one));
                var hit = tree.Find(ToNumerics(from), ToNumerics(direction), float.MaxValue, isSolid);
                sum += !hit.IsThere ? sky is null && _scene.Sky is { } even ? even.Get(direction) : Vector3.Zero : hit.IsFront != turned[hit.Triangle] ? seenFront[hit.Triangle] : seenBack[hit.Triangle];
                open += MathF.Min(hit.Distance / near, 1);
            }

            return (sum / rays, open / rays);
        }

        // gives the color of a place of a triangle. The lamps are left out when their light is already counted
        Vector3 GetSeen(RayHit hit, bool isFront, bool hasLamps)
        {
            var (a, b, c) = (corners[hit.Triangle * 3], corners[(hit.Triangle * 3) + 1], corners[(hit.Triangle * 3) + 2]);
            var w = 1 - hit.U - hit.V;
            var material = materials[hit.Triangle];
            var (near, far) = isFront ? (front, back) : (back, front);
            var light = Mix(near) * GetColor(material, a, b, c, w, hit);
            if (material.Leaf > 0)
            {
                light += Mix(far) * material.LeafColor;
            }

            return hasLamps && isFront ? light + material.Emissive : light;

            Vector3 Mix(Vector3[] values) => (values[_sampleOfVertex[a]] * w) + (values[_sampleOfVertex[b]] * hit.U) + (values[_sampleOfVertex[c]] * hit.V);
        }

        Vector3 GetColor(ModelMaterial material, int a, int b, int c, float w, RayHit hit)
        {
            if (material.BaseMap is not { } image)
            {
                return material.Color;
            }

            var (pixels, at) = GetPixel(image, material, a, b, c, w, hit.U, hit.V);
            return material.Color * new Vector3(s_linear[pixels[at]], s_linear[pixels[at + 1]], s_linear[pixels[at + 2]]);
        }

        bool IsSolid(int triangle, float u, float v)
        {
            var material = materials[triangle];
            if (material.AlphaMode != AlphaMode.Cutout || material.BaseMap is not { } image)
            {
                return true;
            }

            var (pixels, at) = GetPixel(image, material, corners[triangle * 3], corners[(triangle * 3) + 1], corners[(triangle * 3) + 2], 1 - u - v, u, v);
            return pixels[at + 3] >= 128;
        }

        (byte[] Pixels, int At) GetPixel(ModelImage image, ModelMaterial material, int a, int b, int c, float w, float u, float v)
        {
            var picture = images[image];
            var place = (vertices[a].TextureCoordinate * w) + (vertices[b].TextureCoordinate * u) + (vertices[c].TextureCoordinate * v);
            var move = material.GetPlacement(MaterialMap.Base);
            var (x, y) = ((place.X * move.Turn.X) + (place.Y * move.Turn.Y) + move.Move.X, (place.X * move.Turn.Z) + (place.Y * move.Turn.W) + move.Move.Y);
            var (left, top) = (Math.Min((int)(GetPart(x) * picture.Width), picture.Width - 1), Math.Min((int)(GetPart(y) * picture.Height), picture.Height - 1));
            return (picture.Pixels, ((top * picture.Width) + left) * 4);
        }

        Panorama LookAround()
        {
            const int Tries = 4;
            var pixels = new Vector3[Panorama.Width * Panorama.Height];
            Parallel.For(0, Panorama.Height, options, y =>
            {
                for (var x = 0; x < Panorama.Width; x++)
                {
                    var sum = Vector3.Zero;
                    for (var i = 0; i < Tries; i++)
                    {
                        var direction = Panorama.GetDirection(x + 0.25f + (i % 2 * 0.5f), y + 0.25f + (i / 2 * 0.5f));
                        var hit = tree.Find(ToNumerics(_center), ToNumerics(direction), float.MaxValue, isSolid);
                        var seen = hit.IsThere ? GetSeen(hit, hit.IsFront != turned[hit.Triangle], true) : _scene.Sky?.Get(direction) ?? Vector3.Zero;
                        sum += Vector3.Min(seen, new Vector3(30));
                    }

                    pixels[(y * Panorama.Width) + x] = sum / Tries;
                }
            });
            // finds the walls from what most rays meet, and leaves out the few that go through a window
            var far = Vector3.Distance(_scene.Model.Bounds.Min, _scene.Model.Bounds.Max);
            Vector3[] places = [.. Enumerable.Range(0, 4096).Select(i =>
            {
                var up = 1 - ((i + 0.5f) / 2048);
                var (sin, cos) = MathF.SinCos(i * 2.3999632f);
                var direction = new Vector3(cos * MathF.Sqrt(1 - (up * up)), up, sin * MathF.Sqrt(1 - (up * up)));
                var hit = tree.Find(ToNumerics(_center), ToNumerics(direction), far, isSolid);
                return direction * hit.Distance;
            })];
            return new Panorama(pixels, _center, _center + new Vector3(Rank(p => p.X, 0.04f), Rank(p => p.Y, 0.04f), Rank(p => p.Z, 0.04f)), _center + new Vector3(Rank(p => p.X, 0.96f), Rank(p => p.Y, 0.96f), Rank(p => p.Z, 0.96f)));

            float Rank(Func<Vector3, float> get, float part) => places.Select(get).Order().ElementAt((int)(places.Length * part));
        }
    }

    /// <summary>
    /// Puts the light on the corners: its tint in the color, with the reach of the sun in the alpha, then how strong it is on each side in the second coordinates.
    /// </summary>
    public ModelScene Dress(SolvedLight light)
    {
        (_openFront, _openBack) = light.Open;
        Vector3[] suns = [.. light.Sun.Select(isSeen => new Vector3(isSeen ? 1 : 0))];
        ModelPart[] parts = [.. _parts.AsParallel().AsOrdered().Select((part, i) =>
        {
            var vertices = part.Vertices.Select((vertex, j) =>
            {
                var normal = vertex.Normal.LengthSquared() > 0 ? Vector3.Normalize(vertex.Normal) : Vector3.Up;
                var (front, back) = Average(vertex.Position, normal, GetLevel(vertex.Position, part), 1, 0.85f, light.Front, light.Back, _sampleOfVertex[_firsts[i] + j]);
                if (part.Material.Leaf > 0)
                {
                    var through = part.Material.LeafColor / Vector3.Max(part.Material.Color, new Vector3(0.05f));
                    (front, back) = (front + (back * through), back + (front * through));
                }

                // keeps the sun away from the joints of the walls, where the shadows let it through
                var sun = Average(vertex.Position, normal, GetLevel(vertex.Position, part), 1, 1, suns, suns, _sampleOfVertex[_firsts[i] + j]);
                var (one, two) = (GetLargest(front), GetLargest(back));
                var tint = front + back;
                tint /= MathF.Max(GetLargest(tint), 1e-6f);
                return vertex with { Color = new Color(tint.X, tint.Y, tint.Z, MathF.Min(MathF.Max(sun.Front.X, sun.Back.X) * 8, 1)), SecondCoordinate = new Vector2(one, two) };
            });
            return part with { Vertices = [.. vertices] };
        })];
        return new ModelScene(_scene.Model.Name, _scene.Model.Nodes, parts, [], _scene.Model.Warnings);
    }

    private static float GetLargest(Vector3 value) => MathF.Max(value.X, MathF.Max(value.Y, value.Z));

    private static float GetPart(float value) => value - MathF.Floor(value);

    private static Numerics.Vector3 ToNumerics(Vector3 value) => new(value.X, value.Y, value.Z);

    // gives three numbers that are always the same for a sample, so that the light is the same on each computer
    private static Vector3 GetChance(int index, int side)
    {
        var random = unchecked((ulong)((index * 2L) + (side > 0 ? 1 : 0)) * 0x9e3779b97f4a7c15);
        return new Vector3(Next(), Next(), Next());

        float Next()
        {
            // mixes all the digits, because two samples side by side with close numbers would draw stains on a wall
            random = unchecked(random + 0x9e3779b97f4a7c15);
            var mixed = unchecked((random ^ (random >> 30)) * 0xbf58476d1ce4e5b9);
            mixed = unchecked((mixed ^ (mixed >> 27)) * 0x94d049bb133111eb);
            return (float)((mixed ^ (mixed >> 31)) >> 40) / 16777216f;
        }
    }

    // needs less detail far away, where it is not seen
    private float GetDetail(Vector3 place) => _detail * (1 + (Vector3.Distance(place, _center) / (_detail * 250)));

    // leaves the surface by a hair, so that a ray does not meet the triangle that it comes from
    private float GetLift(Sample sample) => MathF.Max(GetSize(sample.Level) * 0.02f, 1e-4f);

    private float GetSize(int level) => _detail * (1 << level);

    // gives larger cells to the leaves of the trees, because there are millions of them
    private int GetLevel(Vector3 place, ModelPart part) => GetLevel(place) + (Foliage.IsThin(part) ? RoughLevels : 0);

    private int GetLevel(Vector3 place) => Math.Clamp((int)MathF.Round(MathF.Log2(GetDetail(place) / _detail)), 0, 20);

    private (int, int, int, int) GetCell(Vector3 place, int level)
    {
        var size = GetSize(level);
        return (level, (int)MathF.Floor(place.X / size), (int)MathF.Floor(place.Y / size), (int)MathF.Floor(place.Z / size));
    }

    private void PlaceSamples()
    {
        var known = new Dictionary<((int, int, int, int) Cell, int Side, int Above), int>();
        for (var i = 0; i < _parts.Length; i++)
        {
            var part = _parts[i];
            for (var j = 0; j + 2 < part.Indices.Length; j += 3)
            {
                var center = (part.Vertices[part.Indices[j]].Position + part.Vertices[part.Indices[j + 1]].Position + part.Vertices[part.Indices[j + 2]].Position) / 3;
                for (var k = 0; k < 3; k++)
                {
                    var vertex = part.Vertices[part.Indices[j + k]];
                    var normal = vertex.Normal.LengthSquared() > 0 ? Vector3.Normalize(vertex.Normal) : Vector3.Up;
                    var level = GetLevel(vertex.Position, part);
                    var cell = GetCell(vertex.Position, level);
                    var side = ((int)MathF.Round(normal.X * 1.5f) * 25) + ((int)MathF.Round(normal.Y * 1.5f) * 5) + (int)MathF.Round(normal.Z * 1.5f);
                    // keeps two planes apart that are close to each other, because one of them often hides the other
                    var above = (int)MathF.Floor(Vector3.Dot(vertex.Position - _center, normal) / GetSize(level) * 4);
                    if (!known.TryGetValue((cell, side, above), out var sample))
                    {
                        if (_cells.TryGetValue(cell, out var others) && others.Count >= MostInCell)
                        {
                            // takes the closest one in a cell that is full, as in a bunch of flowers
                            sample = others.MaxBy(other => Vector3.Dot(_samples[other].Normal, normal) - (Vector3.Distance(_samples[other].Position, vertex.Position) / GetSize(level)));
                            known[(cell, side, above)] = sample;
                            _sampleOfVertex[_firsts[i] + part.Indices[j + k]] = sample;
                            continue;
                        }

                        sample = _samples.Count;
                        known[(cell, side, above)] = sample;
                        // moves away from the border of the triangle, which often touches a wall
                        _samples.Add(new Sample(Vector3.Lerp(vertex.Position, center, 0.25f), normal, level));
                        if (!_cells.TryGetValue(cell, out var list))
                        {
                            list = [];
                            _cells[cell] = list;
                        }

                        list.Add(sample);
                    }

                    _sampleOfVertex[_firsts[i] + part.Indices[j + k]] = sample;
                }
            }
        }
    }

    private List<Emitter> FindEmitters()
    {
        var emitters = new List<Emitter>();
        var sum = 0f;
        foreach (var part in _scene.Model.Parts.Where(part => part.Material.Emissive != Vector3.Zero))
        {
            for (var i = 0; i + 2 < part.Indices.Length; i += 3)
            {
                var (a, b, c) = (part.Vertices[part.Indices[i]], part.Vertices[part.Indices[i + 1]], part.Vertices[part.Indices[i + 2]]);
                var (one, two) = (b.Position - a.Position, c.Position - a.Position);
                var normal = Vector3.Cross(one, two);
                var area = normal.Length() / 2;
                if (area <= 0)
                {
                    continue;
                }

                normal /= area * 2;
                normal *= Vector3.Dot(normal, a.Normal + b.Normal + c.Normal) < 0 ? -1 : 1;
                var strength = GetLargest(part.Material.Emissive);
                sum += area * strength;
                emitters.Add(new Emitter(a.Position, one, two, normal, part.Material.Emissive / strength, sum));
            }
        }

        return emitters;
    }

    // takes the mean of the neighbors on the same surface, which hides the chance of the rays
    private (Vector3[] Front, Vector3[] Back) Smooth(Vector3[] front, Vector3[] back, int reach, float width)
    {
        var (one, two) = (new Vector3[front.Length], new Vector3[back.Length]);
        Parallel.For(0, front.Length, i => (one[i], two[i]) = Average(_samples[i].Position, _samples[i].Normal, _samples[i].Level, reach, width, front, back, i));
        return (one, two);
    }

    private (Vector3 Front, Vector3 Back) Average(Vector3 place, Vector3 normal, int level, int reach, float width, Vector3[] front, Vector3[] back, int fallback)
    {
        var (_, x, y, z) = GetCell(place, level);
        // follows the distance between the corners, which grows more smoothly than the cells
        var size = GetDetail(place) * (1 << (level - GetLevel(place))) * width;
        var (sumFront, sumBack, allFront, allBack) = (Vector3.Zero, Vector3.Zero, 0f, 0f);
        for (var dx = -reach; dx <= reach; dx++)
        {
            for (var dy = -reach; dy <= reach; dy++)
            {
                for (var dz = -reach; dz <= reach; dz++)
                {
                    // leaves out the cells that the surface does not cross
                    if (MathF.Abs((dx * normal.X) + (dy * normal.Y) + (dz * normal.Z)) > 1.8f || !_cells.TryGetValue((level, x + dx, y + dy, z + dz), out var list))
                    {
                        continue;
                    }

                    foreach (var i in list)
                    {
                        var sample = _samples[i];
                        var same = Vector3.Dot(sample.Normal, normal);
                        if (same < 0.8f)
                        {
                            continue;
                        }

                        var to = (sample.Position - place) / size;
                        // counts a sample less when it is above or below the surface, and when something covers it
                        var above = Vector3.Dot(to, normal) * 8;
                        var weight = MathF.Exp(-to.LengthSquared() - (above * above)) * same;
                        var (one, two) = (weight * MathF.Pow(_openFront[i], 8), weight * MathF.Pow(_openBack[i], 8));
                        sumFront += front[i] * one;
                        sumBack += back[i] * two;
                        allFront += one;
                        allBack += two;
                    }
                }
            }
        }

        return (allFront > 1e-6f ? sumFront / allFront : front[fallback], allBack > 1e-6f ? sumBack / allBack : back[fallback]);
    }
}
