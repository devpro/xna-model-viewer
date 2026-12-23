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

    // is as wide as the longest speed, so that the buttons stay under the mouse
    private static readonly int s_speedTextWidth = Hud.Measure("x0.25", TextScale);
    private static readonly int s_speedWidth = (2 * (ButtonSize + (Margin / 2))) + s_speedTextWidth;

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
    /// Tells if a horizontal position, which is measured from the left of the bar, is on the speed or on its buttons.
    /// </summary>
    public static bool IsOverSpeed(int x, int width)
    {
        return x >= GetSpeedStart(width) - (Margin / 2);
    }

    /// <summary>
    /// Gets what a click on the speed does: -1 on the button to slow down, 1 on the one to speed up, and 0 between them.
    /// </summary>
    public static int FindSpeedChange(int x, int width)
    {
        var place = x - GetSpeedStart(width);
        return !IsOverSpeed(x, width) ? 0 : place < ButtonSize + (Margin / 4) ? -1 : place >= s_speedWidth - ButtonSize - (Margin / 4) ? 1 : 0;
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
        DrawSpeed(hud, player.Speed, left + GetSpeedStart(width), top + ((Height - ButtonSize) / 2), isPointed ? s_pointed : s_handle);
    }

    private static void DrawSpeed(Hud hud, float speed, int left, int top, Color color)
    {
        var right = left + s_speedWidth - ButtonSize;
        hud.Rectangle(left, top, ButtonSize, ButtonSize, s_track);
        hud.Rectangle(left + 6, top + 11, 12, 2, color);
        hud.Rectangle(right, top, ButtonSize, ButtonSize, s_track);
        hud.Rectangle(right + 6, top + 11, 12, 2, color);
        hud.Rectangle(right + 11, top + 6, 2, 12, color);

        var text = string.Create(CultureInfo.InvariantCulture, $"x{speed}");
        var textLeft = left + ((s_speedWidth - Hud.Measure(text, TextScale)) / 2);
        hud.Text(text, textLeft, top + 5, speed == 1 ? s_handle : s_pointed, TextScale);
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

    private static int GetSpeedStart(int width)
    {
        return width - Margin - s_speedWidth;
    }

    private static int GetTrackWidth(int width, AnimationPlayer player)
    {
        // measures the longest text, so that the bar keeps its size while the time grows
        return Math.Max(1, GetSpeedStart(width) - TrackStart - (2 * Margin) - Hud.Measure(GetText(player, player.Clip?.Duration ?? 0), TextScale));
    }

    private static string GetText(AnimationPlayer player, float time)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{time:F2}/{player.Clip?.Duration:F2} s");
    }
}
