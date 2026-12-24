using Microsoft.Xna.Framework;

namespace ModelViewer.Drawing;

/// <summary>
/// The light of the whole window: the model, the background and the text.
/// </summary>
/// <param name="Name">The name on the screen.</param>
/// <param name="Top">The color of the background at the top.</param>
/// <param name="Bottom">The color of the background at the bottom.</param>
/// <param name="Light">The strength and the color of the light on the model.</param>
/// <param name="Text">The color that a white text takes.</param>
public sealed record Ambience(string Name, Color Top, Color Bottom, Vector3 Light, Color Text)
{
    /// <summary>
    /// Gets the color of the ground around the model: a little above the background, so that a shadow has something to darken.
    /// </summary>
    public Color Ground => new(Bottom.ToVector3() * 1.35f);

    /// <summary>
    /// Gets the choices. The first one is dark and warm, because a bright screen hurts the eyes of some people.
    /// </summary>
    public static IReadOnlyList<Ambience> All { get; } =
    [
        new("Evening", new Color(17, 15, 14), new Color(46, 38, 32), new Vector3(0.62f, 0.51f, 0.39f), new Color(208, 180, 146)),
        new("Night", new Color(6, 5, 5), new Color(20, 15, 12), new Vector3(0.30f, 0.22f, 0.15f), new Color(150, 118, 86)),
        new("Studio", new Color(38, 44, 58), new Color(104, 114, 132), Vector3.One, Color.White)
    ];
}
