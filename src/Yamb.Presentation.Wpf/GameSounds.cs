using System.IO;
using System.Media;

namespace Yamb.Presentation.Wpf;

/// <summary>
/// The short sound cues used by the game. Everything is synthesised at runtime so the
/// installer does not have to ship audio files.
/// </summary>
public enum GameSound
{
    Roll,
    Hold,
    Score,
    Yamb,
    Win,
    Lose
}

/// <summary>
/// Generates small 16-bit mono WAV files in memory. The waveforms are deliberately
/// simple: noise bursts for the wooden dice clatter and additive sines for the chimes.
/// </summary>
public static class SoundSynth
{
    public const int SampleRate = 44100;

    private const float MasterGain = 0.42f;

    public static byte[] CreateWave(GameSound sound)
    {
        float[] samples = sound switch
        {
            GameSound.Roll => BuildRoll(),
            GameSound.Hold => BuildHold(),
            GameSound.Score => BuildScore(),
            GameSound.Yamb => BuildYamb(),
            GameSound.Win => BuildWin(),
            GameSound.Lose => BuildLose(),
            _ => []
        };

        ApplyGain(samples);
        ApplyFadeOut(samples);
        return Encode(samples);
    }

    private static float[] BuildRoll()
    {
        var random = new Random(1947);
        var buffer = new float[Samples(0.52)];

        for (double at = 0.02; at < 0.22; at += 0.018 + random.NextDouble() * 0.032)
        {
            AddWoodClick(
                buffer,
                at,
                0.24 + random.NextDouble() * 0.16,
                900 + random.NextDouble() * 1500,
                0.005 + random.NextDouble() * 0.008,
                random);
        }

        for (int i = 0; i < 6; i++)
        {
            double at = 0.30 + i * 0.020;
            AddThump(buffer, at, i == 0 ? 0.36 : 0.16, 140, 0.06, random);
            AddWoodClick(buffer, at + 0.003, 0.13, 980 + i * 90, 0.005, random);
        }

        return buffer;
    }

    private static float[] BuildHold()
    {
        var random = new Random(77);
        var buffer = new float[Samples(0.13)];

        AddWoodClick(buffer, 0.0, 0.50, 1380, 0.006, random);
        AddThump(buffer, 0.0, 0.32, 210, 0.028, random);
        return buffer;
    }

    private static float[] BuildScore()
    {
        var buffer = new float[Samples(0.75)];
        AddSoftNote(buffer, 0.00, 392.00, 0.20, 0.42);
        AddSoftNote(buffer, 0.03, 587.33, 0.32, 0.38);
        return buffer;
    }

    private static float[] BuildYamb()
    {
        var buffer = new float[Samples(1.10)];
        AddNote(buffer, 0.00, 523.25, 0.24, 0.24);
        AddNote(buffer, 0.08, 659.25, 0.22, 0.26);
        AddNote(buffer, 0.16, 783.99, 0.20, 0.28);
        AddNote(buffer, 0.24, 1046.50, 0.18, 0.30);
        AddNote(buffer, 0.32, 1318.51, 0.16, 0.32);

        foreach (double frequency in new[] { 523.25, 659.25, 783.99, 1046.50 })
            AddNote(buffer, 0.42, frequency, 0.10, 0.58);

        AddSparkle(buffer, 0.40, 0.10);
        return buffer;
    }

    private static float[] BuildWin()
    {
        var buffer = new float[Samples(1.45)];
        AddNote(buffer, 0.00, 523.25, 0.22, 0.24);
        AddNote(buffer, 0.10, 659.25, 0.20, 0.26);
        AddNote(buffer, 0.20, 783.99, 0.18, 0.28);
        AddNote(buffer, 0.30, 1046.50, 0.16, 0.32);

        foreach (double frequency in new[] { 523.25, 659.25, 783.99, 1046.50 })
            AddNote(buffer, 0.44, frequency, 0.09, 0.85);

        AddSparkle(buffer, 0.46, 0.14);
        return buffer;
    }

    private static float[] BuildLose()
    {
        var buffer = new float[Samples(1.0)];
        AddNote(buffer, 0.00, 440.00, 0.24, 0.34);
        AddNote(buffer, 0.20, 349.23, 0.24, 0.34);
        AddNote(buffer, 0.40, 293.66, 0.24, 0.46);
        return buffer;
    }

    private static void AddWoodClick(
        float[] buffer,
        double at,
        double amplitude,
        double frequency,
        double decaySeconds,
        Random random)
    {
        int start = (int)(at * SampleRate);
        int count = Math.Min(buffer.Length - start, (int)(decaySeconds * 7 * SampleRate));
        for (int i = 0; i < count; i++)
        {
            double time = i / (double)SampleRate;
            double envelope = Math.Exp(-time / decaySeconds);
            double noise = random.NextDouble() * 2 - 1;
            double tone = Math.Sin(2 * Math.PI * frequency * time);
            buffer[start + i] += (float)((noise * 0.7 + tone * 0.3) * envelope * amplitude);
        }
    }

    private static void AddThump(
        float[] buffer,
        double at,
        double amplitude,
        double frequency,
        double decaySeconds,
        Random random)
    {
        int start = (int)(at * SampleRate);
        int count = Math.Min(buffer.Length - start, (int)(decaySeconds * 6 * SampleRate));
        for (int i = 0; i < count; i++)
        {
            double time = i / (double)SampleRate;
            double envelope = Math.Exp(-time / decaySeconds);
            double sweep = frequency * (1 - 0.25 * Math.Min(1, time / decaySeconds));
            double tone = Math.Sin(2 * Math.PI * sweep * time);
            double noise = random.NextDouble() * 2 - 1;
            buffer[start + i] += (float)((tone * 0.8 + noise * 0.2) * envelope * amplitude);
        }
    }

    private static void AddNote(float[] buffer, double at, double frequency, double amplitude, double decaySeconds)
    {
        int start = (int)(at * SampleRate);
        int count = Math.Min(buffer.Length - start, (int)(decaySeconds * 4.5 * SampleRate));
        for (int i = 0; i < count; i++)
        {
            double time = i / (double)SampleRate;
            double attack = Math.Min(1, time / 0.006);
            double envelope = attack * Math.Exp(-time / decaySeconds);
            double tone = Math.Sin(2 * Math.PI * frequency * time)
                + 0.35 * Math.Sin(4 * Math.PI * frequency * time)
                + 0.12 * Math.Sin(6 * Math.PI * frequency * time);
            buffer[start + i] += (float)(tone * envelope * amplitude * 0.55);
        }
    }

    private static void AddSoftNote(float[] buffer, double at, double frequency, double amplitude, double decaySeconds)
    {
        int start = (int)(at * SampleRate);
        int count = Math.Min(buffer.Length - start, (int)(decaySeconds * 6 * SampleRate));
        for (int i = 0; i < count; i++)
        {
            double time = i / (double)SampleRate;
            double attack = Math.Min(1, time / 0.020);
            double envelope = attack * Math.Exp(-time / decaySeconds);
            double tone = Math.Sin(2 * Math.PI * frequency * time)
                + 0.18 * Math.Sin(4 * Math.PI * frequency * time);
            buffer[start + i] += (float)(tone * envelope * amplitude * 0.5);
        }
    }

    private static void AddSparkle(float[] buffer, double at, double amplitude)
    {
        var random = new Random(314);
        int start = (int)(at * SampleRate);
        int count = Math.Min(buffer.Length - start, Samples(0.35));
        for (int i = 0; i < count; i++)
        {
            double time = i / (double)SampleRate;
            double envelope = Math.Exp(-time / 0.09);
            double tone = Math.Sin(2 * Math.PI * (2093 + 300 * Math.Sin(time * 80)) * time);
            double noise = random.NextDouble() * 2 - 1;
            buffer[start + i] += (float)((tone * 0.5 + noise * 0.5) * envelope * amplitude);
        }
    }

    private static void ApplyGain(float[] samples)
    {
        for (int i = 0; i < samples.Length; i++)
            samples[i] *= MasterGain;
    }

    private static void ApplyFadeOut(float[] samples)
    {
        int length = Math.Min(samples.Length, (int)(0.015 * SampleRate));
        for (int i = 0; i < length; i++)
            samples[samples.Length - 1 - i] *= i / (float)length;
    }

    private static int Samples(double seconds) => (int)(seconds * SampleRate);

    private static byte[] Encode(float[] samples)
    {
        int dataSize = samples.Length * sizeof(short);
        using var stream = new MemoryStream(44 + dataSize);
        using var writer = new BinaryWriter(stream);

        writer.Write("RIFF"u8);
        writer.Write(36 + dataSize);
        writer.Write("WAVE"u8);
        writer.Write("fmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(SampleRate);
        writer.Write(SampleRate * sizeof(short));
        writer.Write((short)sizeof(short));
        writer.Write((short)16);
        writer.Write("data"u8);
        writer.Write(dataSize);

        foreach (float sample in samples)
            writer.Write((short)(Math.Clamp(sample, -1f, 1f) * short.MaxValue));

        writer.Flush();
        return stream.ToArray();
    }
}

/// <summary>
/// Plays the generated cues. Playback is best-effort: a machine without an audio
/// device must never break the game.
/// </summary>
public static class GameSounds
{
    private static readonly Dictionary<GameSound, SoundPlayer> Players = new();
    private static readonly object Gate = new();
    private static int _preloaded;

    public static void Preload()
    {
        if (!WpfSettings.SoundEnabled) return;
        if (Interlocked.Exchange(ref _preloaded, 1) == 1) return;

        _ = Task.Run(() =>
        {
            foreach (var sound in Enum.GetValues<GameSound>())
            {
                try
                {
                    lock (Gate)
                    {
                        GetPlayer(sound).Load();
                    }
                }
                catch (Exception ex) when (IsPlaybackUnavailable(ex))
                {
                }
            }
        });
    }

    public static void Play(GameSound sound)
    {
        if (!WpfSettings.SoundEnabled) return;

        try
        {
            lock (Gate)
            {
                GetPlayer(sound).Play();
            }
        }
        catch (Exception ex) when (IsPlaybackUnavailable(ex))
        {
        }
    }

    private static SoundPlayer GetPlayer(GameSound sound)
    {
        if (Players.TryGetValue(sound, out var existing)) return existing;

        var stream = new MemoryStream(SoundSynth.CreateWave(sound), writable: false);
        var player = new SoundPlayer(stream);
        Players[sound] = player;
        return player;
    }

    private static bool IsPlaybackUnavailable(Exception ex) =>
        ex is InvalidOperationException or PlatformNotSupportedException or IOException or UnauthorizedAccessException;
}
