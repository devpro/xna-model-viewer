namespace ModelViewer.Loading;

/// <summary>
/// Finds the image that a model names. Many files keep the path of the computer of the artist, or another image format.
/// </summary>
public static class TextureFinder
{
    private static readonly string[] s_readableExtensions = [".png", ".jpg", ".jpeg", ".tga", ".bmp", ".psd", ".gif", ".dds", ".webp", ".ktx2"];

    // are where a game, or a robot simulator such as Gazebo, keeps its images, next to the folder of its models
    private static readonly string[] s_gameFolders = ["textures", Path.Combine("materials", "textures")];

    // goes up from a file such as models/player/hero.iqm to the folder of the game, and no further
    private const int GameLevels = 2;

    // goes down a few levels only, because a model may lie in a folder as large as the downloads
    private static readonly EnumerationOptions s_search = new()
    {
        RecurseSubdirectories = true,
        MaxRecursionDepth = 2,
        IgnoreInaccessible = true
    };

    public static bool IsReadable(string path)
    {
        return s_readableExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);
    }

    public static string? Find(string modelFolder, string texturePath)
    {
        var path = texturePath.Replace('\\', '/');
        // never follows an absolute path: a network path in an untrusted model would send the credentials of the user to a server
        var isAbsolute = path.StartsWith('/') || path.Contains(':');
        if (!isAbsolute)
        {
            var direct = Path.GetFullPath(Path.Combine(modelFolder, path));
            if (File.Exists(direct) && IsReadable(direct))
            {
                return direct;
            }
        }

        var fileName = path[(path.LastIndexOf('/') + 1)..];
        var stem = Path.GetFileNameWithoutExtension(fileName);
        if (stem.Length == 0)
        {
            return null;
        }

        return FindIn(modelFolder, fileName, stem) ?? FindInGame(modelFolder, fileName, stem);
    }

    private static string? FindInGame(string modelFolder, string fileName, string stem)
    {
        var parent = Directory.GetParent(Path.GetFullPath(modelFolder));
        for (var level = 0; level < GameLevels && parent is not null; level++, parent = parent.Parent)
        {
            // reads this folder only, because the parents can hold anything, such as the pictures of the user
            foreach (var folder in s_gameFolders)
            {
                var textures = Path.Combine(parent.FullName, folder);
                if (Directory.Exists(textures) && FindIn(textures, fileName, stem) is { } file)
                {
                    return file;
                }
            }
        }

        return null;
    }

    private static string? FindIn(string folder, string fileName, string stem)
    {
        var candidates = Directory.EnumerateFiles(folder, "*", s_search)
            .Where(file => IsReadable(file) && string.Equals(Path.GetFileNameWithoutExtension(file), stem, StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();
        return candidates.Find(file => string.Equals(Path.GetFileName(file), fileName, StringComparison.OrdinalIgnoreCase))
               ?? candidates.FirstOrDefault();
    }
}
