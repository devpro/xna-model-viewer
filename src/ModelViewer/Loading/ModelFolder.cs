using Assimp;

namespace ModelViewer.Loading;

/// <summary>
/// Goes through the models of a folder.
/// </summary>
public sealed class ModelFolder
{
    private static readonly HashSet<string> s_extensions = ReadExtensions();

    private readonly List<string> _files;
    private int _index;

    private ModelFolder(List<string> files, int index)
    {
        _files = files;
        _index = index;
    }

    public string? Current => _files.Count > 0 ? _files[_index] : null;

    public int Count => _files.Count;

    public int Position => _index + 1;

    /// <summary>
    /// Opens a folder, or the folder of a file at this file.
    /// </summary>
    public static ModelFolder Open(string path)
    {
        var fullPath = Path.GetFullPath(path);
        if (Directory.Exists(fullPath))
        {
            return new ModelFolder(FindModels(fullPath), 0);
        }

        var parent = Path.GetDirectoryName(fullPath);
        var files = Directory.Exists(parent) ? FindModels(parent) : [];
        var index = files.FindIndex(file => string.Equals(file, fullPath, StringComparison.OrdinalIgnoreCase));
        // keeps a file that is missing or has an unknown extension, so that the import explains the problem
        return index < 0 ? new ModelFolder([fullPath, .. files], 0) : new ModelFolder(files, index);
    }

    public void Move(int step)
    {
        if (_files.Count > 0)
        {
            _index = (_index + step + _files.Count) % _files.Count;
        }
    }

    private static List<string> FindModels(string folder)
    {
        return
        [
            .. Directory.EnumerateFiles(folder)
                .Where(file => s_extensions.Contains(Path.GetExtension(file)))
                .Order(StringComparer.OrdinalIgnoreCase)
        ];
    }

    private static HashSet<string> ReadExtensions()
    {
        using var context = new AssimpContext();
        // leaves .xml out, because nearly every such file is not a model. It still opens by its name.
        return context.GetSupportedImportFormats().Where(extension => extension != ".xml").ToHashSet(StringComparer.OrdinalIgnoreCase);
    }
}
