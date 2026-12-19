using Godot;
using FootballSim;
using System;

internal sealed class StadiumAudio
{
    private readonly AudioStreamPlayer crowd, boot, whistle;
    private const int Rate = 24000;
    private readonly Random noise = new(33);
    private double cheer;
    private int tapFoot;

    public StadiumAudio(Node parent)
    {
        crowd = Voice(parent, 3, 0, -24);
        whistle = Voice(parent, .47, 1880, -18);
        boot = Voice(parent, .17, 98, -10);
        crowd.Play();
    }

    private AudioStreamPlayer Voice(Node parent, double duration, int hz, float volume)
    {
        int count = (int)(Rate * duration);
        var bytes = new byte[count * 2];
        double filtered = 0;
        for (int i = 0; i < count; i++)
        {
            double t = (double)i / Rate;
            filtered += (noise.NextDouble() * 2 - 1 - filtered) * .13;
            double envelope = Math.Min(1, t * 250) * Math.Pow(1 - t / duration, hz == 98 ? 3 : .35);
            double value = hz switch
            {
                0 => filtered * (1.35 + .25 * Math.Sin(2 * Math.PI * t)),
                98 => (.65 * Math.Sin(2 * Math.PI * (hz + 45 * Math.Exp(-40*t)) * t) + filtered) * envelope,
                _ => Math.Sin(2 * Math.PI * hz * t + 3 * Math.Sin(84 * t)) * envelope
            };
            short sample = (short)(Math.Clamp(value, -1, 1) * short.MaxValue);
            bytes[i*2] = (byte)sample;
            bytes[i*2+1] = (byte)(sample >> 8);
        }
        var stream = new AudioStreamWav
        {
            Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = Rate, Data = bytes,
            LoopMode = hz == 0 ? AudioStreamWav.LoopModeEnum.Forward : AudioStreamWav.LoopModeEnum.Disabled,
            LoopEnd = count
        };
        var voice = new AudioStreamPlayer { Stream = stream, VolumeDb = volume, MaxPolyphony = 3 };
        parent.AddChild(voice);
        return voice;
    }

    public void Tick(Match match, Phase last)
    {
        if (match.State != last)
        {
            if (match.State == Phase.Goal) cheer = 3;
            if (match.State is Phase.Play or Phase.Interval or Phase.Finished or Phase.Shootout) whistle.Play();
        }
        var p = match.Players[match.Last];
        if (match.Carrier == p.Id)
        {
            int foot = Math.Sign(Mathf.Cos(p.Stride));
            bool tapped = tapFoot != foot && p.Velocity.LengthSquared() > 1;
            tapFoot = foot;
            if (!tapped) return;
        }
        else if (p.LastAction != match.Tick) return;
        boot.PitchScale = p.Contact == Touch.Laces ? .8f : 1.18f;
        boot.VolumeDb = p.Contact == Touch.Control ? -24 : -8;
        boot.Play();
    }

    public void Stop()
    {
        crowd.Stop();
        boot.Stop();
        whistle.Stop();
    }

    public void Update(double dt)
    {
        cheer = Math.Max(0, cheer - dt);
        crowd.VolumeDb = -24 + 17 * (float)Math.Min(1, cheer);
    }
}
