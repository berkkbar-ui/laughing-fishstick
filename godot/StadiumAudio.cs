using Godot;
using FootballSim;
using System;

internal sealed class StadiumAudio
{
    private readonly AudioStreamPlayer crowd, terrace, boot, whistle, metal, net, tackle, clap;
    public float Crowd = .8f, Effects = .8f, Referee = .7f;
    private System.Numerics.Vector2 lastVelocity;
    private float pressure;
    private static float Gain(float linear) => linear <= 0 ? -80 : Mathf.LinearToDb(linear);
    private const int Rate = 24000;
    private readonly Random noise = new(33);
    private double cheer;
    private int tapFoot;

    public StadiumAudio(Node parent)
    {
        var recording = GD.Load<AudioStreamOggVorbis>("res://Terrace.ogg");
        recording.Loop = true;
        crowd = new AudioStreamPlayer { Stream = recording, VolumeDb = -13 };
        terrace = new AudioStreamPlayer { Stream = recording, VolumeDb = -27, PitchScale = .95f };
        parent.AddChild(crowd); parent.AddChild(terrace); terrace.Play(79);
        metal = Voice(parent, .62, 680, -10);
        net = Voice(parent, .39, 24, -14);
        tackle = Voice(parent, .32, 50, -12);
        clap = Voice(parent, .21, 164, -15);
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
                680 => (.47 * Math.Sin(4272 * t) + .23 * Math.Sin(10052 * t)) * Math.Exp(-8 * t),
                24 => filtered * 2.3 * envelope * (.7 + .3 * Math.Sin(146 * t)),
                50 => (filtered * 1.6 + .32 * Math.Sin(330 * t)) * envelope,
                164 => (filtered + .42 * Math.Sin(1030 * t)) * Math.Exp(-28 * t),
                98 => (.65 * Math.Sin(2 * Math.PI * (hz + 45 * Math.Exp(-40 * t)) * t) + filtered) * envelope,
                _ => Math.Sin(2 * Math.PI * hz * t + 3 * Math.Sin(84 * t)) * envelope
            };
            short sample = (short)(Math.Clamp(value, -1, 1) * short.MaxValue);
            bytes[i * 2] = (byte)sample;
            bytes[i * 2 + 1] = (byte)(sample >> 8);
        }
        var stream = new AudioStreamWav
        {
            Format = AudioStreamWav.FormatEnum.Format16Bits,
            MixRate = Rate,
            Data = bytes,
            LoopMode = hz == 0 ? AudioStreamWav.LoopModeEnum.Forward : AudioStreamWav.LoopModeEnum.Disabled,
            LoopEnd = count
        };
        var voice = new AudioStreamPlayer { Stream = stream, VolumeDb = volume, MaxPolyphony = 3 };
        parent.AddChild(voice);
        return voice;
    }

    public void Tick(Match match, Phase last)
    {
        var b = match.Ball;
        pressure = Math.Clamp((Math.Abs(b.P.X) - 29) / 20, 0, 1);
        if (last == Phase.Play && Math.Abs(b.P.X) > 52.2f && Math.Abs(b.P.Y) < 4.2f &&
            System.Numerics.Vector2.Distance(lastVelocity, b.Velocity) > 11 && match.State == Phase.Play) metal.Play();
        lastVelocity = b.Velocity;
        if (match.State == Phase.Goal && last != Phase.Goal) { net.Play(); terrace.Play(112); }
        if (match.State != last)
        {
            if (match.State == Phase.Goal) cheer = 3;
            if (match.State is Phase.Play or Phase.Interval or Phase.Finished or Phase.Shootout or Phase.FreeKick or Phase.Penalty) whistle.Play();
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
        if (p.Contact == Touch.Tackle) { tackle.Play(); return; }
        if (p.Contact is Touch.Save or Touch.Header or Touch.Block) { clap.Play(); return; }
        boot.PitchScale = p.Contact == Touch.Laces ? .8f : 1.18f;
        boot.VolumeDb = (p.Contact == Touch.Control ? -22 : -7) + Gain(Effects);
        boot.Play();
    }

    public void Stop()
    {
        crowd.Stop(); terrace.Stop(); net.Stop(); metal.Stop(); clap.Stop(); tackle.Stop();
        boot.Stop();
        whistle.Stop();
    }

    public void Update(double dt)
    {
        cheer = Math.Max(0, cheer - dt);
        float excitement = (float)Math.Min(1, cheer);
        crowd.VolumeDb = Gain(Crowd) - 12 + 6 * pressure + 5 * excitement;
        terrace.VolumeDb = Gain(Crowd) - 28 + 9 * pressure + 19 * excitement;
        whistle.VolumeDb = Gain(Referee) - 12;
        metal.VolumeDb = net.VolumeDb = clap.VolumeDb = tackle.VolumeDb = Gain(Effects) - 7;
    }
}
