namespace TheSnake.Services;

/// <summary>
/// Struck wood, made in code. A wooden bar rings at its base note and at 2.76 and 5.4 times that note, and
/// the high notes die first. Everything in the game is built from that one knock.
/// </summary>
public static class WoodSounds
{
    public const int SampleRate = 22050;

    private static readonly double[] Scale = [392, 440, 494, 587, 659];

    private readonly record struct Knock(double Note, double Seconds, double Volume, double At = 0);

    public static byte[] Wav(Sfx sound, int step = 1)
    {
        double note = Scale[Math.Clamp(step, 1, Scale.Length) - 1];
        Knock[] knocks = sound switch
        {
            Sfx.Eat => [new(note, 0.22, 0.5), new(note * 2, 0.12, 0.17, 0.05)],
            Sfx.Turn => [new(190, 0.05, 0.22)],
            Sfx.Golden => [new(587, 0.2, 0.42), new(880, 0.3, 0.42, 0.08)],
            Sfx.PowerUp => [new(330, 0.16, 0.42), new(494, 0.16, 0.42, 0.07), new(659, 0.26, 0.42, 0.14)],
            Sfx.Critter => [new(523, 0.1, 0.34), new(523, 0.1, 0.34, 0.12)],
            Sfx.NearMiss => [new(784, 0.08, 0.24)],
            Sfx.Death => [.. Enumerable.Range(0, 6).Select(i => new Knock(300 - i * 28, 0.12, 0.5, i * 0.07 + i % 2 * 0.015))],
            Sfx.Win => [new(392, 0.3, 0.45), new(494, 0.3, 0.45, 0.12), new(988, 0.45, 0.45, 0.24)],
            _ => [new(330, 0.07, 0.32)],
        };
        return ToWav(Mix(knocks));
    }

    private static float[] Mix(Knock[] knocks)
    {
        var samples = new float[(int)((knocks.Max(k => k.At + k.Seconds) + 0.06) * SampleRate)];
        foreach (var k in knocks)
        {
            int start = (int)(k.At * SampleRate);
            foreach (var (times, volume) in new[] { (1.0, 1.0), (2.76, 0.35), (5.4, 0.12) })
            {
                double note = k.Note * times;
                if (note > SampleRate * 0.45)
                {
                    continue;
                }

                double fall = Math.Log(k.Volume * volume / 0.0005) / (k.Seconds / Math.Sqrt(times));
                for (int i = 0; start + i < samples.Length; i++)
                {
                    double t = i / (double)SampleRate, rise = Math.Min(1, t / 0.002);
                    samples[start + i] += (float)(Math.Sin(2 * Math.PI * note * t) * k.Volume * volume * rise * Math.Exp(-fall * t));
                }
            }
        }

        return samples;
    }

    private static byte[] ToWav(float[] samples)
    {
        using var stream = new MemoryStream();
        using var w = new BinaryWriter(stream);
        w.Write("RIFF"u8);
        w.Write(36 + samples.Length * 2);
        w.Write("WAVEfmt "u8);
        w.Write(16);
        w.Write((short)1);
        w.Write((short)1);
        w.Write(SampleRate);
        w.Write(SampleRate * 2);
        w.Write((short)2);
        w.Write((short)16);
        w.Write("data"u8);
        w.Write(samples.Length * 2);
        foreach (float s in samples)
        {
            w.Write((short)(Math.Clamp(s, -1, 1) * short.MaxValue));
        }

        w.Flush();
        return stream.ToArray();
    }
}
