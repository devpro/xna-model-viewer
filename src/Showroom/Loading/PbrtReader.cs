using System.Globalization;
using Microsoft.Xna.Framework;
using ModelViewer.Scene;
using Showroom.Worlds;

namespace Showroom.Loading;

/// <summary>
/// A light that is so far that its rays are parallel. The direction goes from the scene to the light.
/// </summary>
public sealed record PbrtSun(Vector3 Direction, Vector3 Color);

/// <summary>
/// A scene as its author gave it: the shapes, the place of the camera, and what lights it.
/// The surfaces that give light are the ones with an emissive color.
/// </summary>
public sealed record PbrtScene(ModelScene Model, Vector3 Eye, Vector3 Forward, float FieldOfView, float Exposure, IReadOnlyList<PbrtSun> Suns, SkyImage? Sky);

/// <summary>
/// Reads the scenes of PBRT, the renderer of the book "Physically Based Rendering", in the format of its fourth version.
/// </summary>
public sealed class PbrtReader
{
    // stops a file that includes itself
    private const int DeepestInclude = 8;

    // is the most triangles of a thing that a scene shows many times, such as a tree. A heavier one is made lighter
    private const int LargestCopy = 150_000;

    private static readonly Dictionary<string, Vector3> s_metals = new()
    {
        ["Ag"] = new Vector3(0.97f, 0.96f, 0.91f),
        ["Al"] = new Vector3(0.91f, 0.92f, 0.92f),
        ["Au"] = new Vector3(1, 0.77f, 0.34f),
        ["Cu"] = new Vector3(0.95f, 0.64f, 0.54f),
        ["CuZn"] = new Vector3(0.89f, 0.79f, 0.43f),
        ["MgO"] = new Vector3(0.07f),
        ["TiO2"] = new Vector3(0.2f)
    };

    private readonly string _root;
    private readonly ImageFiles _images = new();
    private readonly Dictionary<string, Paint> _paints = [];
    private readonly Dictionary<string, ModelMaterial?> _materials = [];
    // finds the file of the image of a material again, to put the holes of another image in it
    private readonly Dictionary<string, string> _files = [];
    private readonly Dictionary<string, List<ModelPart>> _objects = [];
    private readonly List<ModelPart> _parts = [];
    private readonly List<string> _warnings = [];
    private readonly List<(Vector3 Direction, Vector3 Color)> _suns = [];
    private readonly Stack<State> _states = new();
    private State _state = new(Matrix.Identity, new ModelMaterial("none") { Color = new Vector3(0.5f) }, null, false);
    private List<ModelPart>? _object;
    private Matrix _camera = Matrix.Identity;
    private float _fieldOfView = 90;
    private float _exposure = 1;
    private SkyImage? _sky;

    private PbrtReader(string root)
    {
        _root = Path.GetFullPath(root);
    }

    // is the material, the light and the place that the next shape takes
    private sealed record State(Matrix Place, ModelMaterial? Material, Vector3? Light, bool IsTurned);

    // is a color, or an image with a color that it is multiplied by
    private sealed record Paint(ModelImage? Image, string? File, Vector3 Color, MapPlacement Placement);

    public static PbrtScene Load(string path)
    {
        var reader = new PbrtReader(Path.GetDirectoryName(Path.GetFullPath(path))!);
        reader.ReadFile(path, 0);
        return reader.Finish(Path.GetFileNameWithoutExtension(path));
    }

    /// <summary>
    /// Cuts the text into words, brackets and texts, without the comments. A text keeps its first quote, which tells it from a word.
    /// </summary>
    public static IEnumerable<string> Cut(string text)
    {
        for (var i = 0; i < text.Length;)
        {
            var start = i;
            if (char.IsWhiteSpace(text[i]))
            {
                i++;
            }
            else if (text[i] == '#')
            {
                while (i < text.Length && text[i] != '\n')
                {
                    i++;
                }
            }
            else if (text[i] is '[' or ']')
            {
                yield return text[i++].ToString();
            }
            else if (text[i] == '"')
            {
                var end = text.IndexOf('"', i + 1);
                i = end < 0 ? text.Length : end + 1;
                yield return text[start..(end < 0 ? text.Length : end)];
            }
            else
            {
                while (i < text.Length && !char.IsWhiteSpace(text[i]) && text[i] is not ('[' or ']' or '"' or '#'))
                {
                    i++;
                }

                yield return text[start..i];
            }
        }
    }

    private PbrtScene Finish(string name)
    {
        // turns a scene whose axes follow the left hand, or all of it would be seen in a mirror
        var turn = _camera.Determinant() > 0 ? Matrix.CreateScale(-1, 1, 1) : Matrix.Identity;
        var up = Vector3.TransformNormal(Vector3.UnitY, Matrix.Invert(_camera));
        if (MathF.Abs(up.Z) > MathF.Abs(up.Y))
        {
            // stands a scene up whose height is along Z
            turn *= Matrix.CreateRotationX(-MathHelper.PiOver2);
        }

        var toWorld = Matrix.Invert(_camera) * turn;
        ModelPart[] parts = [.. _parts.Select(part => Move(part, turn))];
        var sky = _sky is null ? null : _sky with { ToImage = Matrix.Invert(turn) * _sky.ToImage };
        return new PbrtScene(
            new ModelScene(name, [new ModelNode(name, -1, Matrix.Identity)], parts, [], _warnings),
            toWorld.Translation,
            Vector3.Normalize(Vector3.TransformNormal(Vector3.UnitZ, toWorld)),
            MathHelper.ToRadians(_fieldOfView),
            _exposure,
            [.. _suns.Select(sun => new PbrtSun(Vector3.Normalize(Vector3.TransformNormal(sun.Direction, turn)), sun.Color))],
            sky);
    }

    private void ReadFile(string path, int depth)
    {
        if (depth > DeepestInclude)
        {
            throw new InvalidDataException("The scene includes too many files in each other.");
        }

        var words = Cut(File.ReadAllText(path)).ToList();
        var i = 0;
        while (i < words.Count)
        {
            var order = words[i++];
            switch (order)
            {
                case "Include" or "Import":
                    if (FindFile(ReadText()) is { } file)
                    {
                        ReadFile(file, depth + 1);
                    }

                    break;
                case "WorldBegin":
                    _state = _state with { Place = Matrix.Identity };
                    break;
                case "AttributeBegin" or "TransformBegin":
                    _states.Push(_state);
                    break;
                case "AttributeEnd":
                    _state = _states.Count > 0 ? _states.Pop() : _state;
                    break;
                case "TransformEnd":
                    _state = _states.Count > 0 ? _state with { Place = _states.Pop().Place } : _state;
                    break;
                case "ReverseOrientation":
                    _state = _state with { IsTurned = !_state.IsTurned };
                    break;
                case "Identity":
                    _state = _state with { Place = Matrix.Identity };
                    break;
                case "Transform":
                    _state = _state with { Place = ReadMatrix() };
                    break;
                case "ConcatTransform":
                    Add(ReadMatrix());
                    break;
                case "Translate":
                    Add(Matrix.CreateTranslation(ReadVector()));
                    break;
                case "Scale":
                    Add(Matrix.CreateScale(ReadVector()));
                    break;
                case "Rotate":
                    var angle = MathHelper.ToRadians(ReadNumber());
                    Add(Matrix.CreateFromAxisAngle(Vector3.Normalize(ReadVector()), angle));
                    break;
                case "LookAt":
                    Add(LookAt(ReadVector(), ReadVector(), ReadVector()));
                    break;
                case "Camera":
                    ReadText();
                    var lens = ReadValues();
                    _camera = _state.Place;
                    _fieldOfView = lens.GetNumber("fov", 90);
                    break;
                case "Film":
                    ReadText();
                    var film = ReadValues();
                    // counts how sensitive the film is, where 100 changes nothing
                    _exposure = film.GetNumber("iso", 100) / 100;
                    break;
                case "Texture":
                    var (paint, _, kind) = (ReadText(), ReadText(), ReadText());
                    _paints[paint] = MakePaint(kind, ReadValues());
                    break;
                case "MakeNamedMaterial":
                    var name = ReadText();
                    var look = ReadValues();
                    _materials[name] = MakeMaterial(name, look.GetText("type") ?? "diffuse", look);
                    break;
                case "Material":
                    var type = ReadText();
                    _state = _state with { Material = MakeMaterial(type, type, ReadValues()) };
                    break;
                case "NamedMaterial":
                    _state = _state with { Material = _materials.GetValueOrDefault(ReadText()) };
                    break;
                case "AreaLightSource":
                    ReadText();
                    var lamp = ReadValues();
                    _state = _state with { Light = lamp.GetColor("L", Vector3.One) * lamp.GetNumber("scale", 1) };
                    break;
                case "LightSource":
                    AddLight(ReadText(), ReadValues());
                    break;
                case "Shape":
                    AddShape(ReadText(), ReadValues());
                    break;
                case "ObjectBegin":
                    _states.Push(_state);
                    _objects[ReadText()] = _object = [];
                    break;
                case "ObjectEnd":
                    if (_object is not null)
                    {
                        var isHeavy = _object.Sum(part => part.Indices.Length / 3) > LargestCopy;
                        ModelPart[] light = [.. _object.AsParallel().AsOrdered().Select(part => isHeavy ? Foliage.Lighten(part) : part)];
                        _object.Clear();
                        _object.AddRange(light);
                    }

                    _object = null;
                    _state = _states.Count > 0 ? _states.Pop() : _state;
                    break;
                case "ObjectInstance":
                    if (_objects.TryGetValue(ReadText(), out var parts))
                    {
                        _parts.AddRange(parts.Select(part => Move(part, _state.Place)));
                    }

                    break;
                default:
                    // leaves out the orders that only the renderer needs, such as the sampler
                    while (i < words.Count && !char.IsAsciiLetterUpper(words[i][0]))
                    {
                        i++;
                    }

                    break;
            }
        }

        void Add(Matrix place) => _state = _state with { Place = place * _state.Place };

        string ReadText() => i < words.Count && words[i][0] == '"' ? words[i++][1..] : throw new InvalidDataException("The scene has an order without its name.");

        float ReadNumber()
        {
            while (i < words.Count && words[i] is "[" or "]")
            {
                i++;
            }

            return i < words.Count ? ToNumber(words[i++]) : throw new InvalidDataException("The scene is cut.");
        }

        Vector3 ReadVector() => new(ReadNumber(), ReadNumber(), ReadNumber());

        Matrix ReadMatrix()
        {
            float[] values = [.. Enumerable.Range(0, 16).Select(_ => ReadNumber())];
            i += i < words.Count && words[i] == "]" ? 1 : 0;
            return new Matrix(
                values[0], values[1], values[2], values[3], values[4], values[5], values[6], values[7],
                values[8], values[9], values[10], values[11], values[12], values[13], values[14], values[15]);
        }

        Values ReadValues()
        {
            var values = new Values();
            while (i < words.Count && words[i][0] == '"')
            {
                var title = words[i++][1..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
                var items = new List<string>();
                if (i < words.Count && words[i] == "[")
                {
                    for (i++; i < words.Count && words[i] != "]"; i++)
                    {
                        items.Add(words[i]);
                    }

                    i++;
                }
                else if (i < words.Count)
                {
                    items.Add(words[i++]);
                }

                if (title.Length == 2)
                {
                    values.Items[title[1]] = (title[0], items);
                }
            }

            return values;
        }
    }

    // gives the matrix that brings the scene in front of the eye, which looks along Z
    private static Matrix LookAt(Vector3 eye, Vector3 target, Vector3 up)
    {
        var forward = Vector3.Normalize(target - eye);
        var right = Vector3.Normalize(Vector3.Cross(Vector3.Normalize(up), forward));
        var above = Vector3.Cross(forward, right);
        return Matrix.Invert(new Matrix(right.X, right.Y, right.Z, 0, above.X, above.Y, above.Z, 0, forward.X, forward.Y, forward.Z, 0, eye.X, eye.Y, eye.Z, 1));
    }

    private static float ToNumber(string word)
    {
        return float.TryParse(word, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : throw new InvalidDataException($"The scene has {word} in the place of a number.");
    }

    private static ModelPart Move(ModelPart part, Matrix place)
    {
        return place == Matrix.Identity ? part : part.Repeat([place]);
    }

    // finds a file next to the scene, and never outside of its pack
    private string? FindFile(string name)
    {
        var path = Path.GetFullPath(Path.Combine(_root, name));
        if (Path.IsPathRooted(name) || !path.StartsWith(Path.GetDirectoryName(_root)! + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || !File.Exists(path))
        {
            _warnings.Add($"The scene asks for {name}, which is not there.");
            return null;
        }

        return path;
    }

    private Paint MakePaint(string kind, Values values)
    {
        switch (kind)
        {
            case "imagemap" when values.GetText("filename") is { } name:
                var path = FindFile(name);
                // counts from the bottom of the image, as PBRT does, and the coordinates of the vertices are already turned
                var (across, down) = (values.GetNumber("uscale", 1), values.GetNumber("vscale", 1));
                return new Paint(_images.Get(path), path, new Vector3(values.GetNumber("scale", 1)), new MapPlacement(false, new Vector4(across, 0, 0, down), new Vector2(values.GetNumber("udelta", 0), 1 - down - values.GetNumber("vdelta", 0))));
            case "scale":
                var tex = GetPaint(values, "tex", Vector3.One);
                var scale = GetPaint(values, "scale", Vector3.One);
                return tex.Image is null ? scale with { Color = scale.Color * tex.Color } : tex with { Color = tex.Color * scale.Color };
            case "mix" or "checkerboard":
                var (one, two) = (GetPaint(values, "tex1", Vector3.Zero), GetPaint(values, "tex2", Vector3.One));
                var amount = kind == "mix" ? values.GetNumber("amount", 0.5f) : 0.5f;
                return one.Image is not null && amount <= 0.5f ? one : two.Image is not null ? two : new Paint(null, null, Vector3.Lerp(one.Color, two.Color, amount), MapPlacement.Default);
            default:
                return new Paint(null, null, values.GetColor("value", Vector3.One), MapPlacement.Default);
        }
    }

    private Paint GetPaint(Values values, string name, Vector3 fallback)
    {
        return values.GetTexture(name) is { } texture
            ? _paints.GetValueOrDefault(texture, new Paint(null, null, fallback, MapPlacement.Default))
            : new Paint(null, null, values.GetColor(name, fallback), MapPlacement.Default);
    }

    private ModelMaterial? MakeMaterial(string name, string type, Values values)
    {
        // turns the roughness of PBRT, which is the square of the one of glTF, and often its fourth power
        var rough = MathF.Max(values.GetNumber("roughness", 0), MathF.Sqrt(values.GetNumber("uroughness", 0) * values.GetNumber("vroughness", 0)));
        rough = values.GetText("remaproughness") == "false" ? MathF.Sqrt(rough) : MathF.Sqrt(MathF.Sqrt(rough));
        switch (type)
        {
            case "interface" or "":
                return null;
            case "mix":
                var names = values.Items.TryGetValue("materials", out var both) ? both.Values : [];
                return names.Count == 2 ? _materials.GetValueOrDefault(names[values.GetNumber("amount", 0.5f) > 0.5f ? 1 : 0].TrimStart('"')) : new ModelMaterial(name);
            case "dielectric" or "thindielectric":
                return new ModelMaterial(name)
                {
                    // shows only its reflections, because a clear glass has no color of its own
                    Color = Vector3.Zero,
                    Roughness = rough,
                    Transmission = 1,
                    Opacity = 0.06f,
                    AlphaMode = AlphaMode.Blend
                };
            case "conductor" or "coatedconductor":
                var before = type == "conductor" ? "" : "conductor.";
                var shine = GetPaint(values, "reflectance", GetMetal(values, before));
                return Dress(new ModelMaterial(name) { Metallic = 1, Roughness = type == "conductor" ? rough : MathF.Sqrt(MathF.Sqrt(values.GetNumber("conductor.roughness", 0))) }, shine);
            case "measured":
                return MakeMeasured(name, values.GetText("filename") ?? "");
            case "diffusetransmission":
                var sheet = GetPaint(values, "reflectance", new Vector3(0.25f));
                var through = GetPaint(values, "transmittance", new Vector3(0.25f));
                return Dress(new ModelMaterial(name)
                {
                    Roughness = 1,
                    Leaf = 1,
                    LeafColor = through.Color
                }, sheet);
            case "coateddiffuse":
                return Dress(new ModelMaterial(name) { Roughness = rough }, GetPaint(values, "reflectance", new Vector3(0.5f)));
            default:
                return Dress(new ModelMaterial(name) { Roughness = 1 }, GetPaint(values, "reflectance", new Vector3(0.5f)));
        }

        ModelMaterial Dress(ModelMaterial material, Paint paint)
        {
            _files.Remove(name);
            if (paint.File is { } file)
            {
                _files[name] = file;
            }

            return material with
            {
                Color = paint.Color,
                BaseMap = paint.Image,
                AlphaMode = AlphaMode.Opaque,
                Placements = new Dictionary<MaterialMap, MapPlacement> { [MaterialMap.Base] = paint.Placement }
            };
        }
    }

    // finds the color of a metal from its name, or from how it bends and stops the light
    private static Vector3 GetMetal(Values values, string before)
    {
        if (values.GetText(before + "eta") is { } name && name.Split('-') is ["metal", var metal, ..])
        {
            return s_metals.GetValueOrDefault(metal, new Vector3(0.8f));
        }

        if (!values.Items.ContainsKey(before + "eta"))
        {
            return s_metals["Cu"];
        }

        var (eta, k) = (values.GetColor(before + "eta", Vector3.One), values.GetColor(before + "k", Vector3.One));
        var (less, more) = (eta - Vector3.One, eta + Vector3.One);
        return ((less * less) + (k * k)) / ((more * more) + (k * k));
    }

    // guesses the look of a measured surface from the name of its file, which holds thousands of numbers for each angle
    private static ModelMaterial MakeMeasured(string name, string file)
    {
        var (color, metal, rough) = Path.GetFileName(file) switch
        {
            var f when f.Contains("metallic", StringComparison.Ordinal) => (new Vector3(0.5f, 0.51f, 0.53f), 1f, 0.35f),
            var f when f.Contains("blue", StringComparison.Ordinal) => (new Vector3(0.03f, 0.09f, 0.35f), 0f, 0.3f),
            var f when f.Contains("gray", StringComparison.Ordinal) => (new Vector3(0.4f), 0f, 0.8f),
            var f when f.Contains("felt", StringComparison.Ordinal) => (new Vector3(0.7f), 0f, 1f),
            _ => (new Vector3(0.75f), 0f, 0.45f)
        };
        return new ModelMaterial(name)
        {
            Color = color,
            Metallic = metal,
            Roughness = rough,
            AlphaMode = AlphaMode.Opaque
        };
    }

    private void AddLight(string type, Values values)
    {
        var color = values.GetColor("L", Vector3.One) * values.GetNumber("scale", 1);
        if (type == "distant")
        {
            var (from, to) = (values.GetColor("from", Vector3.Zero), values.GetColor("to", Vector3.UnitZ));
            _suns.Add((Vector3.Normalize(Vector3.TransformNormal(from - to, _state.Place)), color));
        }
        else if (type == "infinite" && values.GetText("filename") is { } name)
        {
            if (FindFile(name) is { } path)
            {
                var data = File.ReadAllBytes(path);
                var (pixels, width, height) = path.EndsWith(".exr", StringComparison.OrdinalIgnoreCase) ? ExrReader.Read(data) : SkyImage.ReadPfm(data);
                if (width != height)
                {
                    throw new InvalidDataException("The sky of the scene is not a square.");
                }

                _sky = new SkyImage(pixels, width, color, Matrix.Invert(_state.Place));
            }
        }
        else if (type == "infinite")
        {
            _sky = SkyImage.Even(color);
        }
        else
        {
            _warnings.Add($"The scene has a light of the kind {type}, which is not read.");
        }
    }

    private void AddShape(string type, Values values)
    {
        var material = _state.Material;
        // leaves out a shape that nobody sees, such as a lamp of a photographer
        if (material is null || (values.Items.TryGetValue("alpha", out var alpha) && alpha.Type == "float" && ToNumber(alpha.Values[0]) <= 0))
        {
            return;
        }

        if (values.GetTexture("alpha") is { } cut && _paints.TryGetValue(cut, out var mask) && mask.File is { } shape)
        {
            var full = material;
            material = GetMade($"{material.Name}|{cut}", () => full with
            {
                BaseMap = _images.GetMasked(_files.GetValueOrDefault(full.Name, shape), shape),
                AlphaMode = AlphaMode.Cutout
            });
        }

        if (_state.Light is { } light)
        {
            var dark = material;
            material = GetMade($"{material.Name}|{light}", () => dark with { Emissive = light });
        }

        var mesh = type switch
        {
            "plymesh" when values.GetText("filename") is { } name => FindFile(name) is { } path ? PlyReader.Load(path) : null,
            "trianglemesh" => MakeMesh(values, [.. values.GetNumbers("indices").Select(value => (int)value)]),
            "bilinearmesh" => MakeMesh(values, MakePatches(values)),
            "disk" => MakeDisk(values.GetNumber("radius", 1), values.GetNumber("innerradius", 0), values.GetNumber("height", 0)),
            "sphere" => MakeSphere(values.GetNumber("radius", 1)),
            _ => null
        };
        if (mesh is null)
        {
            _warnings.Add($"A shape of the kind {type} is not shown.");
            return;
        }

        var part = Move(MakePart(mesh, material, _state.IsTurned), _state.Place);
        (_object ?? _parts).Add(part);
    }

    // gives one object for each look, because the triangles of a same object are drawn together
    private ModelMaterial GetMade(string name, Func<ModelMaterial> make)
    {
        if (!_materials.TryGetValue(name, out var material) || material is null)
        {
            material = make() with { Name = name };
            _materials[name] = material;
        }

        return material;
    }

    private static ModelPart MakePart(PlyMesh mesh, ModelMaterial material, bool isTurned)
    {
        var side = isTurned ? -1 : 1;
        if (mesh.Normals.Length > 0)
        {
            ModelVertex[] smooth = [.. mesh.Positions.Select((position, i) => new ModelVertex(position, mesh.Normals[i] * side, Color.White, GetCoordinate(i)))];
            return new ModelPart(material.Name, 0, smooth, mesh.Indices, material, [], []);
        }

        // gives each triangle its own corners, because PBRT shows a shape without normals with flat sides
        var flat = new ModelVertex[mesh.Indices.Length];
        for (var i = 0; i + 2 < flat.Length; i += 3)
        {
            var (a, b, c) = (mesh.Positions[mesh.Indices[i]], mesh.Positions[mesh.Indices[i + 1]], mesh.Positions[mesh.Indices[i + 2]]);
            var normal = Vector3.Cross(b - a, c - a);
            normal = normal.LengthSquared() > 0 ? Vector3.Normalize(normal) * side : Vector3.Up;
            for (var j = 0; j < 3; j++)
            {
                flat[i + j] = new ModelVertex(mesh.Positions[mesh.Indices[i + j]], normal, Color.White, GetCoordinate(mesh.Indices[i + j]));
            }
        }

        return new ModelPart(material.Name, 0, flat, [.. Enumerable.Range(0, flat.Length)], material, [], []);

        Vector2 GetCoordinate(int i) => mesh.Coordinates.Length > i ? new Vector2(mesh.Coordinates[i].X, 1 - mesh.Coordinates[i].Y) : Vector2.Zero;
    }

    private static PlyMesh MakeMesh(Values values, int[] indices)
    {
        Vector3[] positions = [.. values.GetNumbers("P").Chunk(3).Select(p => new Vector3(p[0], p[1], p[2]))];
        Vector3[] normals = [.. values.GetNumbers("N").Chunk(3).Select(p => new Vector3(p[0], p[1], p[2]))];
        Vector2[] coordinates = [.. values.GetNumbers("uv").Chunk(2).Select(p => new Vector2(p[0], p[1]))];
        if (indices.Length == 0 && positions.Length == 3)
        {
            indices = [0, 1, 2];
        }

        if (indices.Any(index => index < 0 || index >= positions.Length) || (normals.Length > 0 && normals.Length != positions.Length))
        {
            throw new InvalidDataException("The scene has a shape with a wrong corner.");
        }

        return new PlyMesh(positions, normals, coordinates, indices);
    }

    // cuts each patch into two triangles, with its corners in the order of PBRT
    private static int[] MakePatches(Values values)
    {
        int[] corners = [.. values.GetNumbers("indices").Select(value => (int)value)];
        corners = corners.Length > 0 ? corners : [0, 1, 2, 3];
        return [.. corners.Chunk(4).Where(c => c.Length == 4).SelectMany(c => new[] { c[0], c[1], c[3], c[0], c[3], c[2] })];
    }

    private static PlyMesh MakeDisk(float radius, float inner, float height)
    {
        const int Steps = 48;
        Vector3[] positions = [.. Enumerable.Range(0, Steps + 1).SelectMany(i =>
        {
            var (sin, cos) = MathF.SinCos(i * MathF.Tau / Steps);
            return new[] { new Vector3(cos * radius, sin * radius, height), new Vector3(cos * inner, sin * inner, height) };
        })];
        int[] indices = [.. Enumerable.Range(0, Steps).SelectMany(i => new[] { i * 2, (i * 2) + 2, (i * 2) + 1, (i * 2) + 1, (i * 2) + 2, (i * 2) + 3 })];
        return new PlyMesh(positions, [.. positions.Select(_ => Vector3.UnitZ)], [], indices);
    }

    private static PlyMesh MakeSphere(float radius)
    {
        var part = Shapes.Sphere("sphere", radius, 24, _ => Color.White, new ModelMaterial("sphere")).Parts[0];
        return new PlyMesh([.. part.Vertices.Select(vertex => vertex.Position)], [.. part.Vertices.Select(vertex => vertex.Normal)], [], part.Indices);
    }

    // holds what comes after the name of an order, such as the size of a shape
    private sealed class Values
    {
        public Dictionary<string, (string Type, List<string> Values)> Items { get; } = [];

        public string? GetText(string name) => Items.TryGetValue(name, out var item) && item.Type != "texture" && item.Values.Count > 0 && (item.Values[0][0] == '"' || item.Type == "bool") ? item.Values[0].TrimStart('"') : null;

        public string? GetTexture(string name) => Items.TryGetValue(name, out var item) && item.Type == "texture" && item.Values.Count > 0 ? item.Values[0].TrimStart('"') : null;

        public IEnumerable<float> GetNumbers(string name) => Items.TryGetValue(name, out var item) ? item.Values.Where(value => value[0] != '"').Select(ToNumber) : [];

        public float GetNumber(string name, float fallback) => Items.TryGetValue(name, out var item) && item.Type is "float" or "integer" && item.Values is [var value, ..] ? ToNumber(value) : fallback;

        public Vector3 GetColor(string name, Vector3 fallback)
        {
            float[] numbers = [.. GetNumbers(name)];
            return numbers.Length switch
            {
                1 when Items[name].Type == "blackbody" => GetHeatColor(numbers[0]),
                1 => new Vector3(numbers[0]),
                3 => new Vector3(numbers[0], numbers[1], numbers[2]),
                _ => fallback
            };
        }

        // gives the color of a hot body, from the curves of Kim and others, with the same strength at each temperature as PBRT does
        private static Vector3 GetHeatColor(float kelvin)
        {
            var heat = 1000 / Math.Clamp(kelvin, 1667, 25000);
            var x = heat > 0.25f
                ? (((((-0.2661239f * heat) - 0.2343589f) * heat) + 0.8776956f) * heat) + 0.179910f
                : (((((-3.0258469f * heat) + 2.1070379f) * heat) + 0.2226347f) * heat) + 0.240390f;
            var y = heat switch
            {
                > 0.45f => (((((-1.1063814f * x) - 1.3481102f) * x) + 2.1855583f) * x) - 0.2021968f,
                > 0.25f => (((((-0.9549476f * x) - 1.3741859f) * x) + 2.0913702f) * x) - 0.1674887f,
                _ => (((((3.0817580f * x) - 5.8733867f) * x) + 3.7511300f) * x) - 0.3700148f
            };
            var (across, depth) = (x / y, (1 - x - y) / y);
            return Vector3.Max(Vector3.Zero, new Vector3((3.2406f * across) - 1.5372f - (0.4986f * depth), (-0.9689f * across) + 1.8758f + (0.0415f * depth), (0.0557f * across) - 0.2040f + (1.0570f * depth)));
        }
    }
}
