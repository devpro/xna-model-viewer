using System.Runtime.InteropServices;
using Assimp;
using Assimp.Configs;
using Microsoft.Xna.Framework;
using ModelViewer.Scene;
using Matrix = Microsoft.Xna.Framework.Matrix;
using Quaternion = Microsoft.Xna.Framework.Quaternion;

namespace ModelViewer.Loading;

/// <summary>
/// Tells why a file cannot be shown.
/// </summary>
public sealed class ModelLoadException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// Reads a model at runtime with Assimp, and hides the differences between the formats.
/// </summary>
public sealed class ModelImporter
{
    private const PostProcessSteps Steps =
        PostProcessSteps.Triangulate | PostProcessSteps.SortByPrimitiveType | PostProcessSteps.GenerateSmoothNormals
        | PostProcessSteps.JoinIdenticalVertices | PostProcessSteps.LimitBoneWeights | PostProcessSteps.FlipUVs;

    // keeps the edges of a box sharp when the file has no normals
    private const float SmoothingAngle = 66;

    // is the rate that Assimp documents for a file that gives none
    private const double DefaultTicksPerSecond = 25;

    // is the rate that DirectX uses for a file that gives none, which Assimp does not tell
    private const double DirectXTicksPerSecond = 4800;

    // is the number of a material without light in Assimp
    private const int UnlitShading = 9;

    // are the places of the three images of the varnish, which Assimp puts under one type
    private const int CoatSlot = 0;
    private const int CoatRoughSlot = 1;
    private const int CoatNormalSlot = 2;

    // are the places of the two images of a fabric
    private const int SheenColorSlot = 0;
    private const int SheenRoughSlot = 1;

    // stops before a file that asks for millions of copies fills the memory
    private const int MostCopiedVertices = 2_000_000;

    private const string FilmExtension = "KHR_materials_iridescence";

    private const float Gamma = 2.2f;

    private readonly string _path;
    private readonly string _folder;
    private readonly string _fileName;
    private readonly bool _isGltf;
    private readonly bool _isDirectX;
    private readonly double _defaultRate;
    private readonly Assimp.Scene _scene;
    private readonly List<ModelNode> _nodes = [];
    private readonly Dictionary<string, int> _nodeIndices = [];
    private readonly List<(int Node, int Mesh)> _meshes = [];
    private readonly Dictionary<string, ModelImage?> _images = [];
    private readonly Dictionary<(ModelImage Image, float Gloss), ModelImage> _glosses = [];
    private readonly List<string> _warnings = [];
    private GltfFile? _file;

    private ModelImporter(Assimp.Scene scene, string path)
    {
        _scene = scene;
        _path = path;
        _folder = Path.GetDirectoryName(Path.GetFullPath(path))!;
        _fileName = Path.GetFileName(path);
        _isGltf = IsGltf(path);
        _isDirectX = Path.GetExtension(path).Equals(".x", StringComparison.OrdinalIgnoreCase);
        _defaultRate = _isDirectX ? DirectXTicksPerSecond : DefaultTicksPerSecond;
    }

    public static ModelScene Load(string path)
    {
        if (!File.Exists(path))
        {
            throw new ModelLoadException($"File not found: {path}");
        }

        try
        {
            using var context = new AssimpContext();
            context.SetConfig(new NormalSmoothingAngleConfig(SmoothingAngle));
            var unpacked = IsGltf(path) ? Unpack(path) : null;
            var scene = Import(Steps);
            // reads the file again without joining the vertices, because Assimp then mixes the coordinates that follow an empty set
            if (scene.Meshes.Exists(mesh => !mesh.HasTextureCoords(0) && mesh.HasTextureCoords(1)))
            {
                scene = Import(Steps & ~PostProcessSteps.JoinIdenticalVertices);
            }

            return new ModelImporter(scene, path).Convert();

            Assimp.Scene Import(PostProcessSteps steps)
            {
                if (unpacked is null)
                {
                    return context.ImportFile(path, steps);
                }

                using var stream = new MemoryStream(unpacked);
                return context.ImportFileFromStream(stream, steps, "glb");
            }
        }
        catch (AssimpException exception)
        {
            throw new ModelLoadException($"Cannot read {Path.GetFileName(path)}: {exception.Message}", exception);
        }
    }

    private static bool IsGltf(string path)
    {
        return Path.GetExtension(path).ToLowerInvariant() is ".gltf" or ".glb" or ".vrm";
    }

    private static byte[]? Unpack(string path)
    {
        try
        {
            return GltfUnpacker.Unpack(path);
        }
        // stops the load only, because a damaged file can fail in many ways
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            throw new ModelLoadException($"Cannot read {Path.GetFileName(path)}: {exception.Message}", exception);
        }
    }

    // turns the column vectors of Assimp into the row vectors of MonoGame
    private static Matrix ToMatrix(System.Numerics.Matrix4x4 value)
    {
        return System.Numerics.Matrix4x4.Transpose(value);
    }

    private ModelScene Convert()
    {
        AddNode(_scene.RootNode, -1);
        // leaves out a material that no part uses, because its missing images would give a warning for nothing
        var used = _scene.Meshes.Select(mesh => mesh.MaterialIndex).ToHashSet();
        var materials = _scene.Materials.Select((material, i) => used.Contains(i) ? ReadMaterial(material) : new ModelMaterial(material.Name)).ToList();
        AddEffects(materials, used);
        if (FindOwnImage(used) is { } image && !materials.Exists(material => material.BaseMap is not null))
        {
            // shows the image as it is, because the color of the material stands for the missing link
            var place = used.First();
            materials[place] = materials[place] with { BaseMap = image, Color = Vector3.One, AlphaMode = AlphaMode.Unknown };
        }

        var file = _isGltf ? OpenGltf() : null;
        var shown = _meshes.Where(entry => _scene.Meshes[entry.Mesh].PrimitiveType.HasFlag(PrimitiveType.Triangle)).ToList();
        IReadOnlyList<(string Name, int?[] Materials)> variants = [];
        if (file is not null)
        {
            _file = file;
            variants = AddVariants(file, materials);
            AddLayers(file, materials);
        }

        var (nodes, visibility) = file is not null ? ReadNodes(file) : (null, []);
        var copies = nodes is not null ? ReadCopies(nodes) : [];
        var parts = shown
            .Select(entry => Repeat(ReadPart(entry.Node, _scene.Meshes[entry.Mesh], materials), copies.GetValueOrDefault(entry.Node)))
            .ToList();
        if (parts.Count == 0 && !_scene.HasAnimations)
        {
            throw new ModelLoadException($"{_fileName} has no triangle: it may hold only points or lines");
        }

        var materialMoves = file is not null && _scene.HasAnimations ? GltfMaterialMoves.Read(file, materials, _warnings) : null;
        // comes before the scene, which takes the warnings as they are
        var lamps = ReadLamps(nodes);
        var scene = new ModelScene(_fileName, _nodes, parts, [.. _scene.Animations.Select((animation, index) => ReadClip(animation, index, parts, materialMoves?.GetValueOrDefault(index) ?? [], visibility.ElementAtOrDefault(index) ?? []))], [.. _warnings.Distinct()])
        {
            Lamps = lamps,
            Variants = ReadVariants(variants, [.. shown.Select(entry => entry.Mesh)], parts, materials)
        };
        // stops here on a damaged file, because the camera cannot frame such a size
        if (!float.IsFinite((scene.Bounds.Max - scene.Bounds.Min).Length()))
        {
            throw new ModelLoadException($"{_fileName} has positions that are not valid");
        }

        return scene;
    }

    /// <summary>
    /// Adds the images that the materials of a DirectX file give to their own shaders.
    /// </summary>
    private void AddEffects(List<ModelMaterial> materials, HashSet<int> used)
    {
        if (!_isDirectX)
        {
            return;
        }

        var effects = DirectXEffects.Read(_path);
        var reflecting = new List<string>();
        foreach (var place in used)
        {
            var material = materials[place];
            if (!effects.TryGetValue(material.Name, out var images))
            {
                continue;
            }

            var baseMap = material.BaseMap ?? (images.Color is { } color ? ReadImage(color, isColor: true) : null);
            materials[place] = material with
            {
                BaseMap = baseMap,
                // shows the image as it is when the color would turn it black
                Color = baseMap is not null && material.Color == Vector3.Zero ? Vector3.One : material.Color,
                AlphaMode = baseMap is not null && material.AlphaMode == AlphaMode.Opaque ? AlphaMode.Unknown : material.AlphaMode,
                NormalMap = material.NormalMap ?? (images.Normal is { } normal ? ReadImage(normal, isColor: false) : null)
            };
            if (images.HasReflections)
            {
                reflecting.Add(material.Name);
            }
        }

        // gives one line only, because every material of a game can have the same reflections
        if (reflecting.Count > 0)
        {
            _warnings.Add($"The image of the reflections is not shown on {(reflecting.Count == 1 ? reflecting[0] : $"{reflecting.Count} materials")}");
        }
    }

    /// <summary>
    /// Gives the image named after the model when the file names none, as a game that keeps this link in a file of its own.
    /// </summary>
    private ModelImage? FindOwnImage(HashSet<int> used)
    {
        // needs a single material, because nothing tells which one the image is for, and leaves out glTF, which always names its images
        var isPlain = !_isGltf && used.Count == 1 && !_scene.Materials[used.First()].GetAllMaterialTextures().Any()
                      && _scene.Meshes.All(mesh => mesh.HasTextureCoords(0) || mesh.HasTextureCoords(1));
        return isPlain && TextureFinder.Find(_folder, _fileName) is { } file ? new ModelImage(file, File.ReadAllBytes(file)) : null;
    }

    /// <summary>
    /// Opens the file a second time when it has something that Assimp leaves out.
    /// </summary>
    private GltfFile? OpenGltf()
    {
        try
        {
            return GltfFile.Open(_path, "KHR_materials_", "KHR_animation_pointer", GltfNodes.VisibilityExtension, GltfNodes.CopiesExtension, "KHR_lights_punctual");
        }
        catch (Exception exception) when (exception is System.Text.Json.JsonException or IOException or OverflowException or ArgumentException)
        {
            _warnings.Add($"A part of the materials is not read: {exception.Message}");
            return null;
        }
    }

    /// <summary>
    /// Hides the nodes that the file hides, and reads when an animation shows them.
    /// </summary>
    private (GltfNodes? Nodes, List<List<VisibilityChannel>> Animations) ReadNodes(GltfFile file)
    {
        try
        {
            var nodes = GltfNodes.Match(file, _nodes);
            var animations = nodes.ReadAnimations();
            foreach (var place in nodes.ReadHidden())
            {
                _nodes[place] = _nodes[place] with { IsVisible = false };
            }

            return (nodes, animations);
        }
        // shows the whole model, because a damaged file can fail in many ways
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            _warnings.Add($"A part of the nodes is not read: {exception.Message}");
            return (null, []);
        }
    }

    private Dictionary<int, List<Matrix>> ReadCopies(GltfNodes nodes)
    {
        try
        {
            return nodes.ReadCopies();
        }
        // shows each part once, because a damaged file can fail in many ways
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            _warnings.Add($"The copies of the parts are not read: {exception.Message}");
            return [];
        }
    }

    private ModelPart Repeat(ModelPart part, List<Matrix>? places)
    {
        // leaves out a part with bones, because they place it and not its node
        if (places is null || part.IsSkinned)
        {
            return part;
        }

        var most = Math.Max(1, MostCopiedVertices / Math.Max(1, part.Vertices.Length));
        if (places.Count > most)
        {
            _warnings.Add($"Only {most} of the {places.Count} copies of {part.Name} are shown");
        }

        return part.Repeat([.. places.Take(most)]);
    }

    /// <summary>
    /// Reads the versions of the model, and adds the materials that only they use.
    /// </summary>
    private IReadOnlyList<(string Name, int?[] Materials)> AddVariants(GltfFile file, List<ModelMaterial> materials)
    {
        var count = materials.Count;
        try
        {
            var variants = GltfVariants.Read(file);
            if (variants.Count == 0)
            {
                return [];
            }

            if (file.Primitives.Count != _scene.MeshCount)
            {
                throw new InvalidDataException("the parts are not the ones of the file");
            }

            var missing = variants.SelectMany(variant => variant.Materials).OfType<int>().Distinct().Where(material => file.FindMaterial(material) < 0).ToList();
            if (missing.Count > 0)
            {
                using var context = new AssimpContext();
                using var stream = new MemoryStream(GltfVariants.WriteMaterials(file, missing));
                var scene = context.ImportFileFromStream(stream, PostProcessSteps.None, "gltf");
                materials.AddRange(scene.Materials.Take(missing.Count).Select(ReadMaterial));
                for (var i = 0; i < missing.Count; i++)
                {
                    file.AddMaterial(missing[i], count + i);
                }
            }

            return variants;
        }
        // shows the model without its versions, because a damaged file can fail in many ways
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            materials.RemoveRange(count, materials.Count - count);
            _warnings.Add($"The versions of the model are not read: {exception.Message}");
            return [];
        }
    }

    private List<ModelVariant> ReadVariants(
        IReadOnlyList<(string Name, int?[] Materials)> variants, IReadOnlyList<int> meshes, List<ModelPart> parts, List<ModelMaterial> materials)
    {
        var result = variants.Select(variant => new ModelVariant(variant.Name, [.. meshes.Select((mesh, part) => FindMaterial(variant.Materials[mesh], part))])).ToList();
        // adds what the file shows first when it is none of its versions, so that it can be seen again
        if (result.Count > 0 && !result.Exists(variant => variant.Materials.Zip(parts, (material, part) => ReferenceEquals(material, part.Material)).All(isSame => isSame)))
        {
            result.Insert(0, new ModelVariant("As in the file", [.. parts.Select(part => part.Material)]));
        }

        return result.Count > 1 ? result : [];

        ModelMaterial FindMaterial(int? material, int part) => material is { } index ? materials[_file!.FindMaterial(index)] : parts[part].Material;
    }

    /// <summary>
    /// Adds what Assimp leaves out of the materials: thin films, glass and brushed metal.
    /// </summary>
    private void AddLayers(GltfFile file, List<ModelMaterial> materials)
    {
        try
        {
            var index = 0;
            foreach (var source in GltfFile.Find(file.Root, "materials")?.EnumerateArray() ?? default)
            {
                var place = file.FindMaterial(index++);
                if (place >= 0 && place < materials.Count && GltfFile.Find(source, "extensions") is { } extensions)
                {
                    materials[place] = AddGloss(file, AddLayers(file, materials[place], extensions), extensions);
                    WarnAboutLayers(materials[place], extensions);
                }
            }
        }
        // shows the model without the rest, because a damaged file can fail in many ways
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            _warnings.Add($"A part of the materials is not read: {exception.Message}");
        }
    }

    private void WarnAboutLayers(ModelMaterial material, System.Text.Json.JsonElement extensions)
    {
        if (GltfFile.Find(extensions, "KHR_materials_retroreflection") is not null)
        {
            _warnings.Add("The material also asks for what is not shown: retroreflection");
        }

        // shares its place in the shader with the images of a fabric, which the other kinds of surface do not have
        if ((material.SpecularMap ?? material.SpecularColorMap) is not null && (material.Sheen != Vector3.Zero || material.Transmission > 0 || material.Leaf > 0))
        {
            _warnings.Add($"The image of the reflections is not shown on {material.Name}");
        }
    }

    private ModelMaterial AddLayers(GltfFile file, ModelMaterial material, System.Text.Json.JsonElement extensions)
    {
        var placements = new Dictionary<MaterialMap, MapPlacement>(material.Placements);
        return material with
        {
            // is absent by default, even when the file gives the rest
            Film = ReadNumber($"{FilmExtension}/iridescenceFactor", 0),
            FilmIor = ReadNumber($"{FilmExtension}/iridescenceIor", 1.3f),
            ThinnestFilm = ReadNumber($"{FilmExtension}/iridescenceThicknessMinimum", 100),
            ThickestFilm = ReadNumber($"{FilmExtension}/iridescenceThicknessMaximum", 400),
            FilmMap = ReadLayerMap($"{FilmExtension}/iridescenceTexture", MaterialMap.Film),
            FilmThicknessMap = ReadLayerMap($"{FilmExtension}/iridescenceThicknessTexture", MaterialMap.FilmThickness),
            Ior = ReadNumber("KHR_materials_ior/ior", 1.5f),
            Dispersion = ReadNumber("KHR_materials_dispersion/dispersion", 0),
            TransmissionMap = ReadLayerMap("KHR_materials_transmission/transmissionTexture", MaterialMap.Transmission),
            Thickness = ReadNumber("KHR_materials_volume/thicknessFactor", 0),
            ThicknessMap = ReadLayerMap("KHR_materials_volume/thicknessTexture", MaterialMap.Thickness),
            GlassColor = ReadColor("KHR_materials_volume/attenuationColor"),
            GlassDistance = ReadNumber("KHR_materials_volume/attenuationDistance", float.PositiveInfinity),
            Anisotropy = ReadNumber("KHR_materials_anisotropy/anisotropyStrength", 0),
            AnisotropyRotation = ReadNumber("KHR_materials_anisotropy/anisotropyRotation", 0),
            AnisotropyMap = ReadLayerMap("KHR_materials_anisotropy/anisotropyTexture", MaterialMap.Anisotropy),
            Leaf = ReadNumber("KHR_materials_diffuse_transmission/diffuseTransmissionFactor", 0),
            LeafMap = ReadLayerMap("KHR_materials_diffuse_transmission/diffuseTransmissionTexture", MaterialMap.Leaf),
            LeafColor = ReadColor("KHR_materials_diffuse_transmission/diffuseTransmissionColorFactor"),
            LeafColorMap = ReadLayerMap("KHR_materials_diffuse_transmission/diffuseTransmissionColorTexture", MaterialMap.LeafColor),
            Scatter = ReadNumber("KHR_materials_scatter/scatterStrengthFactor", 0),
            ScatterMap = ReadLayerMap("KHR_materials_scatter/scatterStrengthTexture", MaterialMap.Scatter),
            ScatterColor = ReadColor("KHR_materials_scatter/multiscatterColorFactor"),
            ScatterColorMap = ReadLayerMap("KHR_materials_scatter/multiscatterColorTexture", MaterialMap.ScatterColor),
            Specular = ReadNumber("KHR_materials_specular/specularFactor", 1),
            SpecularMap = ReadLayerMap("KHR_materials_specular/specularTexture", MaterialMap.Specular),
            SpecularColor = ReadColor("KHR_materials_specular/specularColorFactor"),
            SpecularColorMap = ReadLayerMap("KHR_materials_specular/specularColorTexture", MaterialMap.SpecularColor),
            // stays inside the limits, where the formula would divide by zero
            ScatterDirection = Math.Clamp(ReadNumber("KHR_materials_scatter/scatterAnisotropy", 0), -0.999f, 0.999f),
            Placements = placements
        };

        Vector3 ReadColor(string path) => GltfFile.Find(extensions, path) is { } color
            ? new Vector3(color[0].GetSingle(), color[1].GetSingle(), color[2].GetSingle())
            : Vector3.One;

        float ReadNumber(string path, float fallback) => GltfFile.Find(extensions, path)?.GetSingle() ?? fallback;

        ModelImage? ReadLayerMap(string path, MaterialMap map)
        {
            var texture = GltfFile.Find(extensions, path);
            var (isSecond, move, angle, scale) = GltfFile.ReadPlacement(texture);
            placements[map] = MapPlacement.Create(isSecond, move, angle, scale);
            return Share(file.ReadImage(texture, name => ReadImage(name, isColor: false)));
        }
    }

    /// <summary>
    /// Brings an older kind of material to the one of the viewer: it has a color for its reflections and a gloss, and knows nothing about metal.
    /// </summary>
    private ModelMaterial AddGloss(GltfFile file, ModelMaterial material, System.Text.Json.JsonElement extensions)
    {
        if (GltfFile.Find(extensions, "KHR_materials_pbrSpecularGlossiness") is not { } source)
        {
            return material;
        }

        var color = GltfFile.Find(source, "diffuseFactor") is { } diffuse
            ? new Vector4(diffuse[0].GetSingle(), diffuse[1].GetSingle(), diffuse[2].GetSingle(), diffuse[3].GetSingle())
            : Vector4.One;
        var reflection = GltfFile.Find(source, "specularFactor") is { } specular
            ? new Vector3(specular[0].GetSingle(), specular[1].GetSingle(), specular[2].GetSingle())
            : Vector3.One;
        var gloss = GltfFile.Find(source, "glossinessFactor")?.GetSingle() ?? 1;
        var baseMap = Share(file.ReadImage(GltfFile.Find(source, "diffuseTexture"), name => ReadImage(name, isColor: true)));
        var texture = GltfFile.Find(source, "specularGlossinessTexture");
        var reflectionMap = Share(file.ReadImage(texture, name => ReadImage(name, isColor: false)));
        return material with
        {
            Color = new Vector3(color.X, color.Y, color.Z),
            Opacity = color.W,
            BaseMap = baseMap,
            Metallic = 0,
            MetalMap = null,
            // reflects all the light without a color, so that the color alone tells how much is left
            Ior = 0,
            Specular = 1,
            SpecularMap = null,
            SpecularColor = reflection,
            SpecularColorMap = reflectionMap,
            Roughness = reflectionMap is null ? 1 - gloss : 1,
            RoughMap = reflectionMap is null ? null : ReadGloss(reflectionMap, gloss),
            Placements = new Dictionary<MaterialMap, MapPlacement>(material.Placements)
            {
                [MaterialMap.Base] = Place(GltfFile.Find(source, "diffuseTexture")),
                [MaterialMap.SpecularColor] = Place(texture),
                [MaterialMap.Rough] = Place(texture)
            }
        };

        static MapPlacement Place(System.Text.Json.JsonElement? texture)
        {
            var (isSecond, move, angle, scale) = GltfFile.ReadPlacement(texture);
            return MapPlacement.Create(isSecond, move, angle, scale);
        }
    }

    private ModelImage ReadGloss(ModelImage image, float gloss)
    {
        // gives the same image to the materials that share it, so that the graphics card holds it once
        if (!_glosses.TryGetValue((image, gloss), out var result))
        {
            result = image with { Gloss = gloss };
            _glosses[(image, gloss)] = result;
        }

        return result;
    }

    private void AddNode(Node node, int parent)
    {
        var index = _nodes.Count;
        _nodes.Add(new ModelNode(node.Name, parent, ToMatrix(node.Transform)));
        _nodeIndices.TryAdd(node.Name, index);
        _meshes.AddRange(node.MeshIndices.Select(mesh => (index, mesh)));
        foreach (var child in node.Children)
        {
            AddNode(child, index);
        }
    }

    private static Vector2[] ReadCoordinates(Mesh mesh, int set)
    {
        // turns the image over here when the first set is missing, because Assimp stops at the first empty set
        var isLeftOver = !mesh.HasTextureCoords(0);
        return mesh.HasTextureCoords(set)
            ? [.. mesh.TextureCoordinateChannels[set].Select(value => new Vector2(value.X, isLeftOver ? 1 - value.Y : value.Y))]
            : new Vector2[mesh.VertexCount];
    }

    private ModelPart ReadPart(int node, Mesh mesh, List<ModelMaterial> materials)
    {
        var colors = mesh.HasVertexColors(0) ? mesh.VertexColorChannels[0] : null;
        // ignores colors that are all black, which some exporters write for a mesh that nobody painted
        var hasColors = colors is not null && colors.Exists(color => color.X > 0 || color.Y > 0 || color.Z > 0);
        // takes the second set when it is alone, as some exporters of Collada number it from one
        var coordinates = ReadCoordinates(mesh, mesh.HasTextureCoords(0) ? 0 : 1);
        // repeats the first set, because a material can name a second one that the mesh does not have
        var secondCoordinates = mesh.HasTextureCoords(1) ? ReadCoordinates(mesh, 1) : coordinates;
        var vertices = new ModelVertex[mesh.VertexCount];
        for (var i = 0; i < vertices.Length; i++)
        {
            vertices[i] = new ModelVertex(
                mesh.Vertices[i],
                mesh.HasNormals ? mesh.Normals[i] : Vector3.Up,
                hasColors ? ToVertexColor(colors![i]) : Color.White,
                coordinates[i],
                secondCoordinates[i]);
        }

        int[] indices = [.. mesh.Faces.Where(face => face.IndexCount == 3).SelectMany(face => face.Indices)];
        var (bones, weights) = ReadBones(mesh);
        return new ModelPart(mesh.Name, node, vertices, indices, materials[mesh.MaterialIndex], bones, weights) { Morphs = ReadMorphs(mesh) };
    }

    private static List<ModelMorph> ReadMorphs(Mesh mesh)
    {
        // Assimp gives the place of each vertex in the other shape, and not how far it moves
        return [.. mesh.MeshAnimationAttachments.Select((shape, index) => new ModelMorph(
            string.IsNullOrWhiteSpace(shape.Name) ? $"Shape {index + 1}" : shape.Name,
            shape.Weight,
            Subtract(shape.Vertices, mesh.Vertices),
            Subtract(shape.Normals, mesh.Normals)))];

        Vector3[] Subtract(List<System.Numerics.Vector3> to, List<System.Numerics.Vector3> from)
        {
            // stays still for a list that is missing, as the normals often are
            return to.Count == mesh.VertexCount && from.Count == mesh.VertexCount
                ? [.. to.Zip(from, (a, b) => (Vector3)(a - b))]
                : new Vector3[mesh.VertexCount];
        }
    }

    // stores the colors as an image does, because eight bits are too few for linear values
    private Color ToVertexColor(System.Numerics.Vector4 color)
    {
        return _isGltf
            ? new Color(MathF.Pow(color.X, 1 / Gamma), MathF.Pow(color.Y, 1 / Gamma), MathF.Pow(color.Z, 1 / Gamma))
            : new Color(color.X, color.Y, color.Z);
    }

    private (ModelBone[] Bones, BoneWeights[] Weights) ReadBones(Mesh mesh)
    {
        if (!mesh.HasBones)
        {
            return ([], []);
        }

        var bones = new List<ModelBone>();
        var weights = new BoneWeights[mesh.VertexCount];
        foreach (var bone in mesh.Bones)
        {
            if (!_nodeIndices.TryGetValue(bone.Name, out var node))
            {
                _warnings.Add($"Bone without a node: {bone.Name}");
                continue;
            }

            foreach (var weight in bone.VertexWeights.Where(weight => weight.Weight > 0))
            {
                AddWeight(ref weights[weight.VertexID], bones.Count, weight.Weight);
            }

            bones.Add(new ModelBone(node, ToMatrix(bone.OffsetMatrix)));
        }

        return ([.. bones], weights);
    }

    private static void AddWeight(ref BoneWeights vertex, int bone, float weight)
    {
        var weights = vertex.Weights;
        if (weights.X <= 0)
        {
            weights.X = weight;
            vertex.Bone0 = bone;
        }
        else if (weights.Y <= 0)
        {
            weights.Y = weight;
            vertex.Bone1 = bone;
        }
        else if (weights.Z <= 0)
        {
            weights.Z = weight;
            vertex.Bone2 = bone;
        }
        else if (weights.W <= 0)
        {
            weights.W = weight;
            vertex.Bone3 = bone;
        }

        vertex.Weights = weights;
    }

    private ModelMaterial ReadMaterial(Material material)
    {
        // reads the PBR slot too, because recent exporters leave the classic one empty
        var baseMap = ReadMap(material, isColor: true, TextureType.Diffuse, TextureType.BaseColor);
        var color = material.HasColorDiffuse
            ? new Vector3(material.ColorDiffuse.X, material.ColorDiffuse.Y, material.ColorDiffuse.Z)
            : Vector3.One;
        // shows the image as it is when the color would turn it black
        if (baseMap is not null && color == Vector3.Zero && !_isGltf)
        {
            color = Vector3.One;
        }

        var metalMap = ReadMap(material, isColor: false, TextureType.Metalness, TextureType.GltfMetallicRoughness);
        var roughMap = ReadMap(material, isColor: false, TextureType.Roughness, TextureType.GltfMetallicRoughness);
        var opacityMap = ReadMap(material, isColor: false, TextureType.Opacity);
        var emissiveMap = ReadMap(material, isColor: false, TextureType.Emissive, TextureType.EmissionColor);
        // stays dark without its image, because the whole surface would glow
        var isLightLost = emissiveMap is null && HasMap(material, TextureType.Emissive, TextureType.EmissionColor);
        var emissive = material.HasColorEmissive && !isLightLost
            ? new Vector3(material.ColorEmissive.X, material.ColorEmissive.Y, material.ColorEmissive.Z)
            : Vector3.Zero;
        // lights the image when the color would turn it off, which only glTF means on purpose
        if (emissiveMap is not null && emissive == Vector3.Zero && !_isGltf)
        {
            emissive = Vector3.One;
        }

        return new ModelMaterial(material.Name)
        {
            Color = ToLinear(color),
            Opacity = ReadOpacity(material),
            Transmission = ReadTransmission(material),
            AlphaMode = ReadAlphaMode(material, baseMap, opacityMap),
            AlphaCutoff = ReadFloat(material, "$mat.gltf.alphaCutoff", 0.5f),
            IsSingleSided = ReadIsSingleSided(material),
            Metallic = ReadFloat(material, "$mat.metallicFactor", metalMap is null ? 0 : 1),
            Roughness = ReadFloat(material, "$mat.roughnessFactor", roughMap is null ? ModelMaterial.DefaultRoughness : 1),
            Emissive = ToLinear(emissive) * ReadFloat(material, "$mat.emissiveIntensity", 1),
            NormalScale = ReadFloat(material, "$tex.scale", 1, TextureType.Normals),
            OcclusionStrength = ReadFloat(material, "$tex.strength", 1, TextureType.Lightmap),
            Placements = new Dictionary<MaterialMap, MapPlacement>
            {
                [MaterialMap.Base] = ReadPlacement(material, TextureType.Diffuse, TextureType.BaseColor),
                [MaterialMap.Metal] = ReadPlacement(material, TextureType.Metalness, TextureType.GltfMetallicRoughness),
                [MaterialMap.Rough] = ReadPlacement(material, TextureType.Roughness, TextureType.GltfMetallicRoughness),
                [MaterialMap.Normal] = ReadPlacement(material, TextureType.Normals, TextureType.NormalCamera),
                [MaterialMap.Occlusion] = ReadPlacement(material, TextureType.Lightmap),
                [MaterialMap.Emissive] = ReadPlacement(material, TextureType.Emissive, TextureType.EmissionColor),
                [MaterialMap.Opacity] = ReadPlacement(material, TextureType.Opacity),
                [MaterialMap.Coat] = ReadPlacement(material, FindSlot(material, TextureType.Clearcoat, CoatSlot)),
                [MaterialMap.CoatRough] = ReadPlacement(material, FindSlot(material, TextureType.Clearcoat, CoatRoughSlot)),
                [MaterialMap.CoatNormal] = ReadPlacement(material, FindSlot(material, TextureType.Clearcoat, CoatNormalSlot)),
                [MaterialMap.SheenColor] = ReadPlacement(material, FindSlot(material, TextureType.Sheen, SheenColorSlot)),
                [MaterialMap.SheenRough] = ReadPlacement(material, FindSlot(material, TextureType.Sheen, SheenRoughSlot))
            },
            Coat = ReadFloat(material, "$mat.clearcoat.factor", 0),
            CoatRoughness = ReadFloat(material, "$mat.clearcoat.roughnessFactor", 0),
            CoatNormalScale = ReadFloat(material, "$tex.scale", 1, TextureType.Clearcoat, CoatNormalSlot),
            CoatMap = ReadMap(material, isColor: false, TextureType.Clearcoat, CoatSlot),
            CoatRoughMap = ReadMap(material, isColor: false, TextureType.Clearcoat, CoatRoughSlot),
            CoatNormalMap = ReadMap(material, isColor: false, TextureType.Clearcoat, CoatNormalSlot),
            Sheen = ReadSheen(material),
            SheenRoughness = ReadFloat(material, "$mat.sheen.roughnessFactor", 0),
            SheenColorMap = ReadMap(material, isColor: false, TextureType.Sheen, SheenColorSlot),
            SheenRoughMap = ReadMap(material, isColor: false, TextureType.Sheen, SheenRoughSlot),
            IsUnlit = ReadShading(material) == UnlitShading,
            BaseMap = baseMap,
            MetalMap = metalMap,
            RoughMap = roughMap,
            NormalMap = ReadMap(material, isColor: false, TextureType.Normals, TextureType.NormalCamera),
            // reads this slot in glTF only, because it holds a colored light in the other formats
            OcclusionMap = _isGltf ? ReadMap(material, isColor: false, TextureType.Lightmap) : null,
            EmissiveMap = emissiveMap,
            // uses the alpha of the image when the two are the same
            OpacityMap = opacityMap == baseMap ? null : opacityMap
        };
    }

    private static float ReadFloat(Material material, string name, float fallback, TextureType type = TextureType.None, int slot = 0)
    {
        return material.GetProperty(Material.CreateFullyQualifiedName(name, type, slot)) is { } property ? property.GetFloatValue() : fallback;
    }

    private bool ReadIsSingleSided(Material material)
    {
        // reads glTF only, because the triangles of the older formats often turn the wrong way
        // reads the byte itself, because the property of the library is false whatever the file tells
        return _isGltf && material.GetProperty(Material.CreateFullyQualifiedName("$mat.twosided", TextureType.None, 0))?.RawData is [0, ..];
    }

    private Vector3 ReadSheen(Material material)
    {
        // reads glTF only, because Assimp puts other things under this name for some formats
        var data = _isGltf ? material.GetProperty(Material.CreateFullyQualifiedName("$clr.sheen.factor", TextureType.None, 0))?.RawData : null;
        return data is { Length: >= 3 * sizeof(float) } ? MemoryMarshal.Read<Vector3>(data) : Vector3.Zero;
    }

    private static float ReadTransmission(Material material)
    {
        return MathHelper.Clamp(ReadFloat(material, "$mat.transmission.factor", 0), 0, 1);
    }

    private static TextureSlot? FindSlot(Material material, params ReadOnlySpan<TextureType> types)
    {
        foreach (var type in types)
        {
            if (material.GetMaterialTexture(type, 0, out var slot) && !string.IsNullOrWhiteSpace(slot.FilePath))
            {
                return slot;
            }
        }

        return null;
    }

    private static TextureSlot? FindSlot(Material material, TextureType type, int index)
    {
        return material.GetMaterialTexture(type, index, out var slot) && !string.IsNullOrWhiteSpace(slot.FilePath) ? slot : null;
    }

    private static bool HasMap(Material material, params ReadOnlySpan<TextureType> types)
    {
        return FindSlot(material, types) is not null;
    }

    private MapPlacement ReadPlacement(Material material, params ReadOnlySpan<TextureType> types)
    {
        return ReadPlacement(material, FindSlot(material, types));
    }

    private MapPlacement ReadPlacement(Material material, TextureSlot? found)
    {
        if (found is not { } slot)
        {
            return MapPlacement.Default;
        }

        var placement = MapPlacement.Default with { IsSecond = slot.UVIndex > 0 };
        var name = Material.CreateFullyQualifiedName("$tex.uvtrafo", slot.TextureType, slot.TextureIndex);
        if (material.GetProperty(name)?.RawData is not { Length: >= 5 * sizeof(float) } data)
        {
            return placement;
        }

        // holds the move, then the scale, then the angle
        var values = MemoryMarshal.Cast<byte, float>(data.AsSpan());
        if (values[0] == 0 && values[1] == 0 && values[2] == 1 && values[3] == 1 && values[4] == 0)
        {
            return placement;
        }

        if (!_isGltf)
        {
            // stays as it was, because the other formats do not agree on the direction of the move
            _warnings.Add("Moved or repeated textures are only shown for glTF");
            return placement;
        }

        // Assimp moves the image first, then turns and scales it around its center. glTF scales, turns, then moves from the corner.
        var (sin, cos) = MathF.SinCos(values[4]);
        var fromCenter = new Vector2(values[0] - 0.5f, values[1] - 0.5f);
        return placement with
        {
            Turn = new Vector4(cos * values[2], sin * values[3], -sin * values[2], cos * values[3]),
            Move = new Vector2(
                0.5f + (values[2] * ((cos * fromCenter.X) + (sin * fromCenter.Y))),
                0.5f + (values[3] * ((cos * fromCenter.Y) - (sin * fromCenter.X))))
        };
    }

    private static int ReadShading(Material material)
    {
        // reads the bytes, because the file importers do not agree on the type of this property
        return material.GetNonTextureProperty("$mat.shadingm")?.RawData is { Length: >= 4 } data ? BitConverter.ToInt32(data) : 0;
    }

    private float ReadOpacity(Material material)
    {
        // takes zero as opaque, because some exporters write the transparency in the place of the opacity
        return material.HasOpacity && (_isGltf || material.Opacity > 0) ? MathHelper.Clamp(material.Opacity, 0, 1) : 1;
    }

    private AlphaMode ReadAlphaMode(Material material, ModelImage? baseMap, ModelImage? opacityMap)
    {
        return material.GetNonTextureProperty("$mat.gltf.alphaMode")?.GetStringValue() switch
        {
            "MASK" => AlphaMode.Cutout,
            "BLEND" => AlphaMode.Blend,
            "OPAQUE" => AlphaMode.Opaque,
            _ when ReadOpacity(material) < 1 => AlphaMode.Blend,
            // takes a cut rather than a blend, because leaves and hair are far more common than glass, and need no order
            _ when opacityMap is not null => AlphaMode.Cutout,
            _ => baseMap is null ? AlphaMode.Opaque : AlphaMode.Unknown
        };
    }

    // reads the colors of glTF as they are, because it is the only format that defines them as linear
    private Vector3 ToLinear(Vector3 color)
    {
        return _isGltf ? color : new Vector3(MathF.Pow(color.X, Gamma), MathF.Pow(color.Y, Gamma), MathF.Pow(color.Z, Gamma));
    }

    private ModelImage? ReadMap(Material material, bool isColor, params ReadOnlySpan<TextureType> types)
    {
        return FindSlot(material, types) is { } slot ? ReadImage(slot.FilePath, isColor) : null;
    }

    private ModelImage? ReadMap(Material material, bool isColor, TextureType type, int index)
    {
        return FindSlot(material, type, index) is { } slot ? ReadImage(slot.FilePath, isColor) : null;
    }

    private ModelImage? ReadImage(string path, bool isColor)
    {
        if (!_images.TryGetValue(path, out var image))
        {
            image = GltfVariants.FindImage(path) is { } number && _file is not null ? Share(_file.ReadImage(number, file => ReadImage(file, isColor)))
                : _scene.GetEmbeddedTexture(path) is { } embedded ? ReadEmbeddedImage(path, embedded) : ReadImageFile(path, isColor);
            _images[path] = image;
        }

        return image;
    }

    /// <summary>
    /// Gives the image that Assimp already read when it is the same, so that the graphics card holds it once.
    /// </summary>
    private ModelImage? Share(ModelImage? image)
    {
        for (var i = 0; image is not null && i < _scene.TextureCount; i++)
        {
            if (_scene.Textures[i] is { IsCompressed: true } texture && texture.CompressedData.AsSpan().SequenceEqual(image.Data))
            {
                return ReadImage($"*{i}", isColor: false);
            }
        }

        return image;
    }

    private static ModelImage ReadEmbeddedImage(string name, EmbeddedTexture texture)
    {
        return texture.IsCompressed
            ? new ModelImage(name, texture.CompressedData)
            : new ModelImage(
                name, [], [.. texture.NonCompressedData.Select(texel => new Color(texel.R, texel.G, texel.B, texel.A))],
                texture.Width, texture.Height);
    }

    private ModelImage? ReadImageFile(string path, bool isColor)
    {
        // falls back on the image named after the model, as Quake models do without naming it
        // looks for the name as it is first, because many exporters forget to write a space as glTF asks
        var found = TextureFinder.Find(_folder, path) ?? (_isGltf ? TextureFinder.Find(_folder, Uri.UnescapeDataString(path)) : null);
        if ((found ?? (isColor ? TextureFinder.Find(_folder, _fileName) : null)) is { } file)
        {
            return new ModelImage(file, File.ReadAllBytes(file));
        }

        _warnings.Add($"Texture not found, or in a format that is not read: {path}");
        return null;
    }

    private List<ModelLamp> ReadLamps(GltfNodes? nodes)
    {
        var lamps = new List<ModelLamp>();
        foreach (var light in _scene.Lights)
        {
            var color = new Vector3(light.ColorDiffuse.X, light.ColorDiffuse.Y, light.ColorDiffuse.Z);
            // skips a lamp that is off, but not the light of a whole room, whose color is in another place
            if (color == Vector3.Zero && light.ColorAmbient == System.Numerics.Vector3.Zero)
            {
                continue;
            }

            var isShown = light.LightType is LightSourceType.Directional or LightSourceType.Point or LightSourceType.Spot;
            // leaves out a damaged lamp, whose numbers would spread to the whole picture
            if (!isShown || !_nodeIndices.TryGetValue(light.Name, out var node) || !float.IsFinite(color.LengthSquared()))
            {
                _warnings.Add($"Lamp that is not shown: {light.Name}");
                continue;
            }

            var fade = new Vector3(light.AttenuationConstant, light.AttenuationLinear, light.AttenuationQuadratic);
            // gives the angle from the middle of the beam in glTF, and the one of the whole beam in the other formats
            var part = _isGltf ? 1 : 0.5f;
            lamps.AddRange((nodes?.FindSameLamp(node) ?? [node]).Select(place => new ModelLamp(light.Name, place, light.LightType == LightSourceType.Directional, light.Position, light.Direction, color)
            {
                Fade = fade.X + fade.Y + fade.Z > 0 ? fade : Vector3.UnitX,
                InnerAngle = light.LightType == LightSourceType.Spot ? light.AngleInnerCone * part : null,
                OuterAngle = light.AngleOuterCone * part
            }));
        }

        return lamps;
    }

    private AnimationClip ReadClip(Animation animation, int index, List<ModelPart> parts, List<MaterialChange> materials, List<VisibilityChannel> visibility)
    {
        var rate = animation.TicksPerSecond > 0 ? animation.TicksPerSecond : _defaultRate;
        var channels = animation.NodeAnimationChannels
            .Where(channel => _nodeIndices.ContainsKey(channel.NodeName))
            .Select(channel => new AnimationChannel(
                _nodeIndices[channel.NodeName],
                [.. channel.PositionKeys.Select(key => new Key<Vector3>(ToSeconds(key.Time), key.Value))],
                [.. channel.RotationKeys.Select(key => new Key<Quaternion>(ToSeconds(key.Time), key.Value))],
                [.. channel.ScalingKeys.Select(key => new Key<Vector3>(ToSeconds(key.Time), key.Value))]))
            .ToList();
        var name = string.IsNullOrWhiteSpace(animation.Name) ? $"Animation {index + 1}" : animation.Name;
        // is longer than what Assimp tells when the materials go on after the nodes
        var duration = materials.SelectMany(channel => channel.Times).Concat(visibility.SelectMany(channel => channel.Keys.Select(key => key.Time))).Append(ToSeconds(animation.DurationInTicks)).Max();
        return new AnimationClip(name, duration, channels, [.. animation.MeshMorphAnimationChannels.SelectMany(ReadMorphChannels)]) { Materials = materials, Visibility = visibility };

        IEnumerable<MorphChannel> ReadMorphChannels(MeshMorphAnimationChannel channel)
        {
            // glTF gives the name of the node, and FBX the one of the mesh with a number after a star
            var target = channel.Name.Split('*')[0];
            return Enumerable.Range(0, parts.Count)
                .Where(i => parts[i].Morphs.Count > 0 && (parts[i].Name == target || _nodes[parts[i].Node].Name == target))
                .Select(i => new MorphChannel(i, [.. channel.MeshMorphKeys.Select(key => new Key<float[]>(ToSeconds(key.Time), ReadWeights(key, parts[i].Morphs.Count)))]));
        }

        float ToSeconds(double ticks) => (float)(ticks / rate);
    }

    private static float[] ReadWeights(MeshMorphKey key, int count)
    {
        var weights = new float[count];
        for (var i = 0; i < Math.Min(key.Values.Count, key.Weights.Count); i++)
        {
            var shape = (int)key.Values[i];
            if (shape >= 0 && shape < count)
            {
                weights[shape] = (float)key.Weights[i];
            }
        }

        return weights;
    }
}
