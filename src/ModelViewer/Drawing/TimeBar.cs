using System.Globalization;
using Microsoft.Xna.Framework;
using ModelViewer.Scene;

namespace ModelViewer.Drawing;

/// <summary>
/// Shows where the animation is, under the model, and tells which time is under the mouse.
/// </summary>
public static class TimeBar
{
    public const int Height = 36;

    private const int TextScale = 2;
    private const int Margin = 12;
    private const int TrackHeight = 4;
    private const int ButtonSize = 24;
    private const int TrackStart = Margin + ButtonSize + Margin;
    private const int SmallestKeyGap = 4;

    // stays close to the background, because the bar is there all the time and the model is what to look at
    private static readonly Color s_track = new(58, 56, 54);
    private static readonly Color s_done = new(104, 92, 76);
    private static readonly Color s_handle = new(150, 134, 112);
    private static readonly Color s_pointed = new(214, 170, 90);

    /// <summary>
    /// Tells if a horizontal position, which is measured from the left of the bar, is on the button that plays and pauses.
    /// </summary>
    public static bool IsOverButton(int x)
    {
        return x < Margin + ButtonSize + (Margin / 2);
    }

    /// <summary>
    /// Gets the place in the animation of a horizontal position, which is measured from the left of the bar.
    /// </summary>
    public static float FindPosition(int x, int width, AnimationPlayer player)
    {
        return Math.Clamp((x - TrackStart) / (float)GetTrackWidth(width, player), 0, 1);
    }

    public static void Draw(Hud hud, AnimationPlayer player, int left, int top, int width, bool isPointed)
    {
        if (player.Clip is not { Duration: > 0 } clip)
        {
            return;
        }

        var trackWidth = GetTrackWidth(width, player);
        var trackLeft = left + TrackStart;
        var y = top + ((Height - TrackHeight) / 2);
        var done = (int)(trackWidth * player.Time / clip.Duration);
        hud.Rectangle(left, top, width, Height, Color.Black * 0.35f);
        DrawButton(hud, player.IsPaused, left + Margin, top + ((Height - ButtonSize) / 2), isPointed ? s_pointed : s_handle);
        hud.Rectangle(trackLeft, y, trackWidth, TrackHeight, s_track);
        hud.Rectangle(trackLeft, y, done, TrackHeight, s_done);
        // leaves out the keys when they are too close to be told apart
        if (clip.KeyTimes.Count * SmallestKeyGap <= trackWidth)
        {
            foreach (var time in clip.KeyTimes)
            {
                hud.Rectangle(trackLeft + (int)(trackWidth * time / clip.Duration), y - 5, 1, 3, s_done);
            }
        }

        hud.Rectangle(trackLeft + done - 1, y - 5, 3, TrackHeight + 10, isPointed ? s_pointed : s_handle);
        hud.Text(GetText(player, player.Time), trackLeft + trackWidth + Margin, top + 11, s_handle, TextScale);
    }

    /// <summary>
    /// Draws what a click does: a triangle to play, or two bars to pause.
    /// </summary>
    private static void DrawButton(Hud hud, bool isPaused, int left, int top, Color color)
    {
        hud.Rectangle(left, top, ButtonSize, ButtonSize, s_track);
        if (!isPaused)
        {
            hud.Rectangle(left + 7, top + 6, 3, 12, color);
            hud.Rectangle(left + 14, top + 6, 3, 12, color);
            return;
        }

        for (var x = 0; x < 6; x++)
        {
            hud.Rectangle(left + 7 + (x * 2), top + 6 + x, 2, 12 - (2 * x), color);
        }
    }

    private static int GetTrackWidth(int width, AnimationPlayer player)
    {
        // measures the longest text, so that the bar keeps its size while the time grows
        return Math.Max(1, width - TrackStart - (2 * Margin) - Hud.Measure(GetText(player, player.Clip?.Duration ?? 0), TextScale));
    }

    private static string GetText(AnimationPlayer player, float time)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{time:F2}/{player.Clip?.Duration:F2} s x{player.Speed}");
    }
}
