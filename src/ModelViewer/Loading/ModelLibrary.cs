using Assimp;

namespace ModelViewer.Loading;

/// <summary>
/// The models of one folder and of the folders under it.
/// </summary>
public sealed record ModelPack(string Name, IReadOnlyList<string> Files);

/// <summary>
/// Goes through packs of models.
/// </summary>
public sealed class ModelLibrary
{
    private const string LibraryFolder = "library";

    // are read by Assimp, but hold no model, or are nearly always something else. Such a file still opens by its name.
    private static readonly string[] s_ignoredExtensions = [".xml", ".raw", ".md5anim", ".md5camera"];

    private static readonly HashSet<string> s_extensions = ReadExtensions();

    // stops at some depth, because any folder can be dropped on the window, even a whole disk
    private static readonly EnumerationOptions s_deepSearch = new()
    {
        RecurseSubdirectories = true,
        MaxRecursionDepth = 5,
        IgnoreInaccessible = true
    };

    private readonly List<ModelPack> _allPacks;
    private int _pack;
    private int _file;
    private string? _lastFound;

    private ModelLibrary(IEnumerable<ModelPack> packs, int file = 0)
    {
        _allPacks = [.. packs];
        Packs = _allPacks;
        _file = file;
    }

    /// <summary>
    /// Gets the packs, with only the models that the filter keeps.
    /// </summary>
    public IReadOnlyList<ModelPack> Packs { get; private set; }

    public string Filter { get; private set; } = "";

    public bool IsEmpty => _allPacks.Count == 0;

    public ModelPack? Pack => Packs.Count > 0 ? Packs[_pack] : null;

    public string? Current => Pack?.Files[_file];

    /// <summary>
    /// Gets if the library was looked for and not found, so that the viewer can tell how to download it.
    /// </summary>
    public bool IsLibraryMissing { get; private init; }

    public int PackIndex => _pack;

    public int FileIndex => _file;

    /// <summary>
    /// Opens the models that come with the viewer, then the downloaded library when it is there.
    /// </summary>
    public static ModelLibrary OpenDefault(string baseFolder)
    {
        var examples = FindFolder(baseFolder, "Models") is { } folder ? ReadPack("Examples", folder, isDeep: true) : null;
        var library = FindFolder(baseFolder, LibraryFolder);
        return new ModelLibrary([.. AsList(examples), .. library is null ? [] : ReadSubfolders(library)]) { IsLibraryMissing = library is null };
    }

    /// <summary>
    /// Opens a folder with one pack for each folder in it, or the folder of a file at this file.
    /// </summary>
    public static ModelLibrary Open(string path)
    {
        var fullPath = Path.GetFullPath(path);
        if (Directory.Exists(fullPath))
        {
            return new ModelLibrary([.. AsList(ReadPack(GetName(fullPath), fullPath, isDeep: false)), .. ReadSubfolders(fullPath)]);
        }

        var parent = Path.GetDirectoryName(fullPath);
        var pack = Directory.Exists(parent) ? ReadPack(GetName(parent), parent, isDeep: false) : null;
        var files = pack?.Files.ToList() ?? [];
        var index = files.FindIndex(file => string.Equals(file, fullPath, StringComparison.OrdinalIgnoreCase));
        // keeps a file that is missing or has an unknown extension, so that the import explains the problem
        return index < 0
            ? new ModelLibrary([new ModelPack(pack?.Name ?? "File", [fullPath, .. files])])
            : new ModelLibrary([pack!], index);
    }

    /// <summary>
    /// Keeps the models that have every word of a text in their name or in the one of their pack.
    /// The selected model stays selected when it is one of them.
    /// </summary>
    public void SetFilter(string text)
    {
        // goes back to the last model after a filter that finds nothing
        var current = _lastFound = Current ?? _lastFound;
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        Filter = text;
        Packs = words.Length == 0
            ? _allPacks
            : [.. _allPacks.Select(pack => pack with { Files = [.. pack.Files.Where(file => IsMatch(pack, file, words))] }).Where(pack => pack.Files.Count > 0)];
        (_pack, _file) = (0, 0);
        for (var i = 0; i < Packs.Count && current is not null; i++)
        {
            var file = Packs[i].Files.ToList().IndexOf(current);
            if (file >= 0)
            {
                (_pack, _file) = (i, file);
                return;
            }
        }
    }

    /// <summary>
    /// Selects the next or the previous model, and goes on in the pack beside at the end of this one.
    /// </summary>
    public void Move(int step)
    {
        if (Pack is not { } pack)
        {
            return;
        }

        _file += step;
        if (_file >= pack.Files.Count)
        {
            MovePack(1);
        }
        else if (_file < 0)
        {
            MovePack(-1);
            _file = Pack.Files.Count - 1;
        }
    }

    public void MovePack(int step)
    {
        if (Packs.Count > 0)
        {
            _pack = (_pack + step + Packs.Count) % Packs.Count;
            _file = 0;
        }
    }

    public void SelectPack(int pack)
    {
        if (pack >= 0 && pack < Packs.Count)
        {
            (_pack, _file) = (pack, 0);
        }
    }

    public void Select(int file)
    {
        if (Pack is { } pack && file >= 0 && file < pack.Files.Count)
        {
            _file = file;
        }
    }

    private static bool IsMatch(ModelPack pack, string file, string[] words)
    {
        var name = $"{pack.Name} {Path.GetFileName(file)}";
        return words.All(word => name.Contains(word, StringComparison.OrdinalIgnoreCase));
    }

    private static List<ModelPack> AsList(ModelPack? pack)
    {
        return pack is null ? [] : [pack];
    }

    private static string GetName(string folder)
    {
        return Path.GetFileName(Path.TrimEndingDirectorySeparator(folder));
    }

    /// <summary>
    /// Looks for a folder next to the program, then above it, because a build runs from the inside of the repository.
    /// </summary>
    private static string? FindFolder(string start, string name)
    {
        for (var folder = new DirectoryInfo(start); folder is not null; folder = folder.Parent)
        {
            var candidate = Path.Combine(folder.FullName, name);
            if (Directory.Exists(candidate))
            {
                return candidate;
            }

            // never leaves the repository, where a folder of the same name can hold anything
            if (Path.Exists(Path.Combine(folder.FullName, ".git")))
            {
                return null;
            }
        }

        return null;
    }

    private static IEnumerable<ModelPack> ReadSubfolders(string folder)
    {
        return Directory.EnumerateDirectories(folder, "*", new EnumerationOptions { IgnoreInaccessible = true })
            // leaves out a download that is not finished
            .Where(path => !GetName(path).StartsWith('.'))
            .Order(StringComparer.OrdinalIgnoreCase)
            .Select(path => ReadPack(GetName(path), path, isDeep: true))
            .OfType<ModelPack>();
    }

    private static ModelPack? ReadPack(string name, string folder, bool isDeep)
    {
        var options = isDeep ? s_deepSearch : new EnumerationOptions { IgnoreInaccessible = true };
        List<string> files =
        [
            .. Directory.EnumerateFiles(folder, "*", options)
                .Where(file => s_extensions.Contains(Path.GetExtension(file)))
                .Order(StringComparer.OrdinalIgnoreCase)
        ];
        return files.Count > 0 ? new ModelPack(name, files) : null;
    }

    private static HashSet<string> ReadExtensions()
    {
        using var context = new AssimpContext();
        return context.GetSupportedImportFormats().Except(s_ignoredExtensions).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }
}
