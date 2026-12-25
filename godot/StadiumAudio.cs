using Godot;
using FootballSim;
using System;

internal sealed class StadiumAudio
{
    private readonly AudioStreamPlayer crowd, terrace, boot, whistle, metal, net, tackle, clap, blast, step, choice;
    // Whether a power shot can be heard.
    public bool Thumps => blast.Playing;
    public readonly Crowd Stands;
    public float Crowd = .8f, Effects = .8f, Referee = .7f;
    private System.Numerics.Vector2 lastVelocity;
    private Phase last;
    private float pressure;
    private static float Gain(float linear) => linear <= 0 ? -80 : Mathf.LinearToDb(linear);
    private const int Rate = 24000;
    private readonly Random noise = new(33);
    private Match match = null!;
    private double cheer, sigh;
    private float duck;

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
        blast = Voice(parent, .42, 62, -4);
        step = Voice(parent, .06, 1175, -24);
        choice = Voice(parent, .16, 784, -20);
        crowd.Play();
        Stands = new(parent);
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
                // A deep thump that sinks, and the crack of leather on top of it.
                62 => 1.5 * Math.Sin(2 * Math.PI * (44 * t + 1.6 * (1 - Math.Exp(-22 * t)))) * Math.Exp(-9 * t) * Math.Min(1, t * 400)
                    + (3.2 * filtered + .35 * Math.Sin(1900 * t)) * Math.Exp(-55 * t),
                // The menus: a dry tick, and a soft note with its fifth.
                1175 => Math.Sin(2 * Math.PI * hz * t) * Math.Exp(-90 * t) * Math.Min(1, t * 900),
                784 => (.6 * Math.Sin(2 * Math.PI * hz * t) + .4 * Math.Sin(3 * Math.PI * hz * t)) * Math.Exp(-26 * t) * Math.Min(1, t * 600),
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
            Data = bytes
        };
        var voice = new AudioStreamPlayer { Stream = stream, VolumeDb = volume, MaxPolyphony = 3 };
        parent.AddChild(voice);
        return voice;
    }

    // The cursor of a menu has moved, or something was chosen.
    public void Click(bool chosen)
    {
        var voice = chosen ? choice : step;
        voice.VolumeDb = Gain(Effects) - (chosen ? 18 : 22);
        voice.Play();
    }

    // Follow a new match. known: the same match as far as it is certain, for what the crowd and the referee make of it.
    public void Load(Match match, Match known, Fixture fixture)
    {
        Stands.Load(known, fixture);
        cheer = sigh = 0;
        match.Contacted += Strike;
        known.Happened += Hear;
        this.match = match;
        Array.Fill(struck, -1000);
        Array.Fill(tapped, -1000);
        Array.Fill(tackled, -1000);
        rang = -1000;
        Rewind();
    }

    // An online match has gone back. What is heard again was heard already.
    public void Rewind() => (lastVelocity, last) = (match.Ball.Velocity, match.State);

    // The ticks at which each man was last heard to strike, touch and tackle, and the frame of the goal to ring.
    private readonly int[] struck = new int[22], tapped = new int[22], tackled = new int[22];
    private int rang;

    // Whether this is a new sound and not the same one, which a correction has moved by a few ticks.
    private bool New(ref int before)
    {
        bool fresh = Math.Abs(match.Tick - before) > 8;
        before = match.Tick;
        return fresh;
    }

    private void Hear(Incident e)
    {
        switch (e.Kind)
        {
            case Moment.Goal:
                cheer = 7;
                net.Play();
                terrace.Play(112);
                break;
            case Moment.Miss or Moment.Save:
                sigh = 1.6;
                break;
            case Moment.Foul or Moment.Offside or Moment.Penalty or Moment.KickOff or Moment.HalfTime or Moment.FullTime:
                whistle.Play();
                break;
        }
    }

    private void Strike(ContactEvent e)
    {
        if (!New(ref struck[e.Player])) return;
        if (e.Save || e.Kind == Kick.Header)
        {
            clap.Play();
            return;
        }
        if (e.Kind == Kick.Throw) return;
        if (e.Kind == Kick.Shot && match.Players[e.Player].KickStyle == Style.Power)
        {
            blast.VolumeDb = Gain(Effects) - 3;
            blast.Play();
            return;
        }
        float speed = match.Ball.Velocity.Length();
        boot.PitchScale = 1.25f - .018f * Math.Min(26, speed);
        boot.VolumeDb = Gain(Effects) - 16 + .4f * Math.Min(26, speed);
        boot.Play();
    }

    public void Tick()
    {
        var b = match.Ball;
        pressure = match.State == Phase.Play ? Math.Clamp((Math.Abs(b.P.X) - 25) / 22, 0, 1) : pressure * .995f;
        // Post or bar: the ball changes course sharply at the frame of the goal.
        if (last == Phase.Play && Math.Abs(b.P.X) > 52.2f && Math.Abs(b.P.Y) < 4.2f && match.State == Phase.Play &&
            System.Numerics.Vector2.Distance(lastVelocity, b.Velocity) > 11 && New(ref rang)) metal.Play();
        (lastVelocity, last) = (b.Velocity, match.State);
        foreach (var p in match.Players)
        {
            if (p.TouchTick == match.Tick && New(ref tapped[p.Id]))
            {
                boot.PitchScale = 1.3f;
                boot.VolumeDb = Gain(Effects) - 22;
                boot.Play();
            }
            if (p.LastAction == match.Tick && p.Contact == Touch.Tackle && New(ref tackled[p.Id])) tackle.Play();
        }
    }

    public void Stop()
    {
        crowd.Stop(); terrace.Stop(); net.Stop(); metal.Stop(); clap.Stop(); tackle.Stop();
        boot.Stop(); blast.Stop();
        whistle.Stop();
        Stands.Stop();
    }

    // speaking: the commentator is, and the crowd gives way a little.
    public void Update(double dt, bool speaking, bool playing)
    {
        duck = Mathf.MoveToward(duck, speaking ? 1 : 0, (float)dt * 4);
        Stands.Level = Crowd * (1 - .3f * duck);
        Stands.Update((float)dt, pressure, playing);
        cheer = Math.Max(0, cheer - dt);
        sigh = Math.Max(0, sigh - dt);
        float excitement = (float)Math.Max(Math.Min(1, cheer * .5), .55 * Math.Min(1, sigh));
        crowd.VolumeDb = Gain(Crowd) - 12 - 3 * duck + 6 * pressure + 5 * excitement;
        terrace.VolumeDb = Gain(Crowd) - 28 - 3 * duck + 9 * pressure + 19 * excitement;
        whistle.VolumeDb = Gain(Referee) - 12;
        metal.VolumeDb = net.VolumeDb = clap.VolumeDb = tackle.VolumeDb = Gain(Effects) - 7;
    }
}
