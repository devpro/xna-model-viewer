using ModelViewer.Scene;

namespace Showroom.Worlds;

/// <summary>
/// Gives one object for the same surface in many models, so that its images are read once and its triangles are drawn together.
/// </summary>
public sealed class SharedMaterials
{
    private readonly World _world;
    private readonly Dictionary<(string Path, float? Gloss), ModelImage> _images = [];
    private readonly List<IReadOnlyDictionary<MaterialMap, MapPlacement>> _placements = [];
    private readonly Dictionary<(ModelMaterial Material, Look Look), ModelMaterial> _materials = [];

    public SharedMaterials(World world)
    {
        _world = world;
    }

    /// <summary>
    /// Gets the first material that looks the same, and gives it its look in the world.
    /// </summary>
    public ModelMaterial Get(ModelMaterial material, Look look)
    {
        var shared = material with
        {
            BaseMap = Get(material.BaseMap),
            NormalMap = Get(material.NormalMap),
            MetalMap = Get(material.MetalMap),
            RoughMap = Get(material.RoughMap),
            OcclusionMap = Get(material.OcclusionMap),
            EmissiveMap = Get(material.EmissiveMap),
            OpacityMap = Get(material.OpacityMap),
            Placements = Get(material.Placements)
        };
        if (_materials.TryGetValue((shared, look), out var first))
        {
            return first;
        }

        _materials[(shared, look)] = shared;
        _world.Looks[shared] = look;
        return shared;
    }

    // makes two materials with the same placements equal, because a record compares its dictionaries as objects
    private IReadOnlyDictionary<MaterialMap, MapPlacement> Get(IReadOnlyDictionary<MaterialMap, MapPlacement> placements)
    {
        var first = _placements.Find(known => known.Count == placements.Count && placements.All(item => known.TryGetValue(item.Key, out var place) && place == item.Value));
        if (first is null)
        {
            first = placements;
            _placements.Add(first);
        }

        return first;
    }

    private ModelImage? Get(ModelImage? image)
    {
        // leaves an image that is inside a model as it is, because two models can give the same name to different ones
        if (image is null || image.Pixels is not null || !Path.IsPathFullyQualified(image.Name))
        {
            return image;
        }

        var key = (Path.GetFullPath(image.Name), image.Gloss);
        if (!_images.TryGetValue(key, out var first))
        {
            first = image;
            _images[key] = first;
        }

        return first;
    }
}
