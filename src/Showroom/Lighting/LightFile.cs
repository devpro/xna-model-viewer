using System.IO.Compression;
using Microsoft.Xna.Framework;

namespace Showroom.Lighting;

/// <summary>
/// Keeps the light of a scene next to it, because it takes a minute to compute.
/// </summary>
public static class LightFile
{
    // changes with the way the light is computed, so that an old file is not read
    private const int Version = 4;

    private static int s_works;

    /// <summary>
    /// Gets if some light is being computed, so that the screen can tell why a scene takes long.
    /// </summary>
    public static bool IsWorking => Volatile.Read(ref s_works) > 0;

    /// <summary>
    /// Reads the light of a file, or computes it when the file is not there or belongs to something else.
    /// </summary>
    public static SolvedLight Get(string path, string key, int samples, Func<SolvedLight> solve)
    {
        try
        {
            if (File.Exists(path) && Read(path, key, samples) is { } known)
            {
                return known;
            }
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            // computes the light again, which replaces the broken file
        }

        SolvedLight light;
        Interlocked.Increment(ref s_works);
        try
        {
            light = solve();
        }
        finally
        {
            Interlocked.Decrement(ref s_works);
        }

        try
        {
            Write(path, key, light);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // shows the scene in any case, and computes its light again the next time
        }

        return light;
    }

    private static SolvedLight? Read(string path, string key, int samples)
    {
        using var reader = new BinaryReader(new GZipStream(File.OpenRead(path), CompressionMode.Decompress));
        if (reader.ReadInt32() != Version || reader.ReadString() != key || reader.ReadInt32() != samples)
        {
            return null;
        }

        var (front, back) = (ReadAll(samples), ReadAll(samples));
        var around = new Panorama(ReadAll(Panorama.Width * Panorama.Height), ReadOne(), ReadOne(), ReadOne());
        return new SolvedLight(front, back, around) 
        {
            Open = (ReadOpen(), ReadOpen()),
            Sun = [.. Enumerable.Range(0, samples).Select(_ => reader.ReadBoolean())]
        };

        float[] ReadOpen() => [.. Enumerable.Range(0, samples).Select(_ => reader.ReadByte() / 255f)];

        Vector3 ReadOne() => new(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());

        Vector3[] ReadAll(int count)
        {
            var values = new Vector3[count];
            for (var i = 0; i < count; i++)
            {
                values[i] = new Vector3((float)reader.ReadHalf(), (float)reader.ReadHalf(), (float)reader.ReadHalf());
            }

            return values;
        }
    }

    private static void Write(string path, string key, SolvedLight light)
    {
        // writes beside the file first, so that a stop in the middle never leaves half of it
        var draft = path + ".part";
        using (var writer = new BinaryWriter(new GZipStream(File.Create(draft), CompressionLevel.Fastest)))
        {
            writer.Write(Version);
            writer.Write(key);
            writer.Write(light.Front.Length);
            foreach (var value in light.Front.Concat(light.Back).Concat(light.Around.Pixels))
            {
                writer.Write((Half)value.X);
                writer.Write((Half)value.Y);
                writer.Write((Half)value.Z);
            }

            foreach (var value in new[] { light.Around.Center, light.Around.Min, light.Around.Max })
            {
                writer.Write(value.X);
                writer.Write(value.Y);
                writer.Write(value.Z);
            }

            foreach (var value in light.Open.Front.Concat(light.Open.Back))
            {
                writer.Write((byte)(value * 255));
            }

            foreach (var isSeen in light.Sun)
            {
                writer.Write(isSeen);
            }
        }

        File.Move(draft, path, true);
    }
}
