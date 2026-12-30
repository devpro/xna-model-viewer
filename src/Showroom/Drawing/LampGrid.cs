using Microsoft.Xna.Framework;
using Showroom.Worlds;

namespace Showroom.Drawing;

/// <summary>
/// Tells for each square of the ground which lamps reach it, so that a scene can have hundreds of them.
/// </summary>
public sealed class LampGrid
{
    public const int Size = 96;

    // is written in the shader too
    public const int LampsPerCell = 24;

    public LampGrid(IReadOnlyList<Lamp> lamps)
    {
        Lamps = lamps;
        Cells = new float[Size * Size * LampsPerCell];
        if (lamps.Count == 0)
        {
            return;
        }

        var min = new Vector2(lamps.Min(lamp => lamp.Place.X - lamp.Radius), lamps.Min(lamp => lamp.Place.Z - lamp.Radius));
        var max = new Vector2(lamps.Max(lamp => lamp.Place.X + lamp.Radius), lamps.Max(lamp => lamp.Place.Z + lamp.Radius));
        Corner = min;
        CellSize = MathF.Max(max.X - min.X, max.Y - min.Y) / Size;
        Parallel.For(0, Size, z =>
        {
            // uses one list for the whole row, because a scene whose lamps move makes the grid again for each picture
            var chosen = new List<(int Index, float Light)>();
            for (var x = 0; x < Size; x++)
            {
                var center = min + (new Vector2(x + 0.5f, z + 0.5f) * CellSize);
                chosen.Clear();
                for (var i = 0; i < lamps.Count; i++)
                {
                    var light = GetLight(lamps[i], center);
                    if (light > 0)
                    {
                        chosen.Add((i, light));
                    }
                }

                chosen.Sort((a, b) => a.Light == b.Light ? a.Index.CompareTo(b.Index) : b.Light.CompareTo(a.Light));
                for (var i = 0; i < Math.Min(chosen.Count, LampsPerCell); i++)
                {
                    // starts at one, because zero means that there is no lamp
                    Cells[(((z * Size) + x) * LampsPerCell) + i] = chosen[i].Index + 1;
                }
            }
        });
    }

    public IReadOnlyList<Lamp> Lamps { get; }

    public Vector2 Corner { get; }

    public float CellSize { get; } = 1;

    public float[] Cells { get; }

    private float GetLight(Lamp lamp, Vector2 center)
    {
        // counts from the closest point of the square, or a lamp could stop at its border
        var far = MathF.Max(0, Vector2.Distance(center, new Vector2(lamp.Place.X, lamp.Place.Z)) - (CellSize * 0.75f));
        var part = far / lamp.Radius;
        return part >= 1 ? 0 : (lamp.Color.X + lamp.Color.Y + lamp.Color.Z) * (1 - (part * part)) / (1 + (12 * part * part));
    }
}
