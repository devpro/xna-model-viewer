namespace ModelViewer.Loading;

/// <summary>
/// Finds the image that a model names. Many files keep the path of the computer of the artist, or another image format.
/// </summary>
public static class TextureFinder
{
    private static readonly string[] s_readableExtensions = [".png", ".jpg", ".jpeg", ".tga", ".bmp", ".psd", ".gif", ".dds", ".webp"];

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

        var candidates = Directory.EnumerateFiles(modelFolder, "*", s_search)
            .Where(file => IsReadable(file) && string.Equals(Path.GetFileNameWithoutExtension(file), stem, StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();
        return candidates.Find(file => string.Equals(Path.GetFileName(file), fileName, StringComparison.OrdinalIgnoreCase))
               ?? candidates.FirstOrDefault();
    }
}
