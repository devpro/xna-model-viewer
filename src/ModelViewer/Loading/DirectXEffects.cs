using System.Text;
using System.Text.RegularExpressions;

namespace ModelViewer.Loading;

/// <summary>
/// The images that a material gives to its own shader.
/// </summary>
public sealed record EffectImages(string? Color, string? Normal, bool HasReflections);

/// <summary>
/// Reads the shaders of a DirectX .x file, as the games of XNA have, because Assimp leaves them out with their images.
/// </summary>
public static partial class DirectXEffects
{
    private const string EffectName = "EffectInstance";

    /// <summary>
    /// Gives the images of each material that has a shader, by the name of the material.
    /// </summary>
    public static Dictionary<string, EffectImages> Read(string path)
    {
        var result = new Dictionary<string, EffectImages>();
        var file = File.ReadAllBytes(path);
        // leaves out the files without a shader, and the ones that are not a text
        if (!IsText(file) || file.AsSpan().IndexOf(Encoding.ASCII.GetBytes(EffectName)) < 0)
        {
            return result;
        }

        var name = "";
        foreach (Match match in Entries().Matches(Encoding.Latin1.GetString(file)))
        {
            if (match.Groups["key"] is not { Success: true, Value: var key })
            {
                name = match.Groups["name"].Value;
                continue;
            }

            // has no name to be found again by
            if (name.Length == 0)
            {
                continue;
            }

            var images = result.GetValueOrDefault(name, new EffectImages(null, null, false));
            var value = match.Groups["value"].Value;
            result[name] = key.ToLowerInvariant() switch
            {
                "diffusetexture" => images with { Color = value },
                "normaltexture" => images with { Normal = value },
                "reflectioncubetexture" => images with { HasReflections = true },
                _ => images
            };
        }

        return result;
    }

    private static bool IsText(ReadOnlySpan<byte> file)
    {
        return file.Length > 12 && file.StartsWith("xof "u8) && file.Slice(8, 3).SequenceEqual("txt"u8);
    }

    [GeneratedRegex("""(?<!\w)Material(\s+(?<name>[^\s{]+))?\s*\{|EffectParamString\s*\{\s*"(?<key>[^"]*)"\s*;\s*"(?<value>[^"]*)"\s*;""")]
    private static partial Regex Entries();
}
