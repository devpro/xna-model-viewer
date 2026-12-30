using Microsoft.Xna.Framework.Audio;
using NVorbis;

namespace Showroom.Loading;

/// <summary>
/// Plays the music and the sounds of a hall. The files are read by another thread, because a piece of music takes a second.
/// </summary>
public sealed class Sounds : IDisposable
{
    private const float FadeSpeed = 0.7f;
    private const int HighestRate = 48000;

    private readonly Dictionary<string, Task<SoundEffect?>> _files = [];
    private readonly bool _isSilent;
    private SoundEffectInstance? _music;
    private SoundEffectInstance? _leaving;
    private SoundEffectInstance? _sound;
    private string? _musicPath;
    private string? _soundPath;
    private bool _isSoundWaiting;
    private float _fade;

    public Sounds(bool isSilent)
    {
        _isSilent = isSilent;
    }

    public float MusicVolume { get; set; } = 0.6f;

    public float SoundVolume { get; set; } = 0.8f;

    public void PlayMusic(string? path)
    {
        if (path == _musicPath)
        {
            return;
        }

        _leaving?.Dispose();
        (_leaving, _music, _musicPath, _fade) = (_music, null, path, 0);
        Get(path);
    }

    public void PlaySound(string path)
    {
        (_soundPath, _isSoundWaiting) = (path, true);
        Get(path);
    }

    public void Update(float seconds)
    {
        if (_music is null && Get(_musicPath) is { IsCompletedSuccessfully: true, Result: { } music })
        {
            _music = music.CreateInstance();
            _music.IsLooped = true;
            _music.Volume = 0;
            _music.Play();
        }

        _fade = Math.Min(1, _fade + (seconds * FadeSpeed));
        if (_music is not null)
        {
            _music.Volume = _fade * MusicVolume;
        }

        if (_leaving is not null)
        {
            _leaving.Volume = Math.Max(0, Math.Min(_leaving.Volume, MusicVolume) - (seconds * FadeSpeed));
            if (_leaving.Volume <= 0)
            {
                _leaving.Dispose();
                _leaving = null;
            }
        }

        if (_isSoundWaiting && Get(_soundPath) is { IsCompletedSuccessfully: true, Result: { } sound })
        {
            _sound?.Dispose();
            _sound = sound.CreateInstance();
            _sound.Volume = SoundVolume;
            _sound.Play();
            _isSoundWaiting = false;
        }
    }

    /// <summary>
    /// Forgets the files of a hall, whose music can take 50 MB.
    /// </summary>
    public void Clear()
    {
        foreach (var instance in new[] { _music, _leaving, _sound })
        {
            instance?.Dispose();
        }

        (_music, _leaving, _sound, _musicPath, _isSoundWaiting) = (null, null, null, null, false);
        foreach (var file in _files.Values)
        {
            file.ContinueWith(task => task.Result?.Dispose(), TaskContinuationOptions.OnlyOnRanToCompletion);
        }

        _files.Clear();
    }

    public void Dispose()
    {
        Clear();
    }

    /// <summary>
    /// Counts the samples to join in one, because MonoGame refuses a rate above 48000, and some games have sounds at 96000.
    /// </summary>
    public static int GetStep(int rate) => Math.Max(1, (rate + HighestRate - 1) / HighestRate);

    /// <summary>
    /// Replaces each group of samples by its average, at the start of the same array, and returns the new count.
    /// </summary>
    public static int Join(float[] samples, int count, int channels, int step)
    {
        if (step == 1)
        {
            return count;
        }

        var groups = count / (channels * step);
        for (var i = 0; i < groups; i++)
        {
            for (var channel = 0; channel < channels; channel++)
            {
                var sum = 0f;
                for (var j = 0; j < step; j++)
                {
                    sum += samples[(((i * step) + j) * channels) + channel];
                }

                samples[(i * channels) + channel] = sum / step;
            }
        }

        return groups * channels;
    }

    private Task<SoundEffect?>? Get(string? path)
    {
        if (path is null || _isSilent)
        {
            return null;
        }

        if (!_files.TryGetValue(path, out var file))
        {
            file = Task.Run(() => Read(path));
            _files[path] = file;
        }

        return file;
    }

    private static SoundEffect? Read(string path)
    {
        if (!File.Exists(path))
        {
            return null;
        }

        if (path.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
        {
            using var stream = File.OpenRead(path);
            return SoundEffect.FromStream(stream);
        }

        using var reader = new VorbisReader(path);
        var channels = reader.Channels;
        var step = GetStep(reader.SampleRate);
        var floats = new float[reader.SampleRate * channels];
        using var samples = new MemoryStream();
        for (var count = reader.ReadSamples(floats, 0, floats.Length); count > 0; count = reader.ReadSamples(floats, 0, floats.Length))
        {
            var length = Join(floats, count, channels, step);
            for (var i = 0; i < length; i++)
            {
                var value = (short)(Math.Clamp(floats[i], -1, 1) * short.MaxValue);
                samples.WriteByte((byte)value);
                samples.WriteByte((byte)(value >> 8));
            }
        }

        return new SoundEffect(samples.ToArray(), reader.SampleRate / step, channels == 1 ? AudioChannels.Mono : AudioChannels.Stereo);
    }
}
