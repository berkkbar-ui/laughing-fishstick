using Godot;
using FootballSim;
using System;

internal sealed class StadiumAudio
{
    // The stadium all around, and the ticks of the menus.
    private readonly AudioStreamPlayer crowd, terrace, step, choice;
    // What happens on the pitch is heard from where it happens.
    private readonly AudioStreamPlayer3D boot, whistle, metal, net, tackle, clap, blast;
    public readonly Rumble Rumble = new();
    // Something is heard on the pitch: what, and where.
    public event Action<string, Vector3>? Heard;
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
    private double cheer, sigh, blowIn;
    private int blows;
    private System.Numerics.Vector2 blowAt;
    private float duck;

    public StadiumAudio(Node parent)
    {
        Echo();
        var recording = GD.Load<AudioStreamOggVorbis>("res://sounds/Terrace.ogg");
        recording.Loop = true;
        crowd = new AudioStreamPlayer { Stream = recording, VolumeDb = -13 };
        terrace = new AudioStreamPlayer { Stream = recording, VolumeDb = -27, PitchScale = .95f };
        parent.AddChild(crowd); parent.AddChild(terrace); terrace.Play(79);
        metal = Voice(parent, nameof(metal), .62, 680);
        net = Voice(parent, nameof(net), .39, 24);
        tackle = Voice(parent, nameof(tackle), .32, 50);
        clap = Voice(parent, nameof(clap), .21, 164);
        whistle = Voice(parent, nameof(whistle), .55, Whistle);
        boot = Voice(parent, nameof(boot), .17, 98);
        blast = Voice(parent, nameof(blast), .42, 62);
        parent.AddChild(step = new AudioStreamPlayer { Stream = Sound(.06, 1175) });
        parent.AddChild(choice = new AudioStreamPlayer { Stream = Sound(.16, 784) });
        crowd.Play();
        Stands = new(parent);
    }

    // What is heard on the pitch comes back from the stands: the nearest are some 45 m from the middle, the furthest three times as far.
    private const string Pitch = "Pitch";
    private const float Speed = 343, Stand = 45;
    private static void Echo()
    {
        if (AudioServer.GetBusIndex(Pitch) >= 0) return;
        int bus = AudioServer.BusCount;
        AudioServer.AddBus(bus);
        AudioServer.SetBusName(bus, Pitch);
        // Crowds and cloth swallow the high notes, and the open roof lets most of the rest out: how much of it stays is a guess that nobody has heard yet.
        AudioServer.AddBusEffect(bus, new AudioEffectReverb { PredelayMsec = 1000 * 2 * Stand / Speed, PredelayFeedback = .22f, RoomSize = .82f, Damping = .72f, Hipass = .12f, Wet = .16f, Dry = 1, Spread = 1 });
    }

    // As loud as it is from the camera that follows play, a little louder close by, and fainter from the far end.
    private AudioStreamPlayer3D Voice(Node parent, string name, double duration, int hz)
    {
        var voice = new AudioStreamPlayer3D { Name = name, Stream = Sound(duration, hz), MaxPolyphony = 3, UnitSize = 60, MaxDb = 4, AttenuationFilterDb = 0, Bus = Pitch };
        parent.AddChild(voice);
        return voice;
    }

    private void Play(AudioStreamPlayer3D voice, System.Numerics.Vector2 at, float height = .2f)
    {
        voice.Position = new(at.X, height, -at.Y);
        voice.Play();
        Heard?.Invoke(voice.Name, voice.Position);
    }

    private AudioStreamWav Sound(double duration, int hz)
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
                _ => Blow(t, filtered) * envelope
            };
            short sample = (short)(Math.Clamp(value, -1, 1) * short.MaxValue);
            bytes[i * 2] = (byte)sample;
            bytes[i * 2 + 1] = (byte)(sample >> 8);
        }
        return new AudioStreamWav
        {
            Format = AudioStreamWav.FormatEnum.Format16Bits,
            MixRate = Rate,
            Data = bytes
        };
    }

    // A referee's whistle has no pea any more, but three short pipes of slightly different length, closed at one end (US patent 5086726). Each sounds with a wave
    // four times as long as it is, and together they beat, which makes the trill. 24 to 27 mm fit into such a whistle.
    private const int Whistle = 3300;
    private static readonly double[] Pipes = [.0268, .0255, .0243];
    private static double Blow(double t, double breath)
    {
        // The pressure of the breath takes some 30 ms to build up, and the note rises with it.
        double sum = 0, rise = 1 - .04 * Math.Exp(-t / .012);
        foreach (double length in Pipes)
        {
            double turns = Speed / (4 * length) * rise * t;
            sum += Math.Sin(2 * Math.PI * turns) + .12 * Math.Sin(6 * Math.PI * turns);
        }
        return .27 * sum + .10 * breath;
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
        blows = 0;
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
                Play(net, match.Ball.P, 1);
                Rumble.Goal(match.ScoringTeam);
                terrace.Play(112);
                break;
            case Moment.Miss or Moment.Save:
                sigh = 1.6;
                break;
            case Moment.Foul or Moment.Offside or Moment.Penalty or Moment.KickOff or Moment.HalfTime or Moment.FullTime:
                // Once for a stop, twice for the break and three times for the end.
                blows = e.Kind == Moment.FullTime ? 3 : e.Kind == Moment.HalfTime ? 2 : 1;
                blowIn = 0;
                blowAt = match.Ball.P;
                break;
        }
    }

    private void Strike(ContactEvent e)
    {
        if (!New(ref struck[e.Player])) return;
        if (e.Save || e.Kind == Kick.Header)
        {
            Play(clap, e.Point, e.PointHeight);
            return;
        }
        if (e.Kind == Kick.Throw) return;
        bool power = e.Kind == Kick.Shot && match.Players[e.Player].KickStyle == Style.Power;
        if (e.Kind == Kick.Shot) Rumble.Shot(e.Player, power);
        if (power)
        {
            blast.VolumeDb = Gain(Effects) - 3;
            Play(blast, e.Point);
            return;
        }
        float speed = match.Ball.Velocity.Length();
        boot.PitchScale = 1.25f - .018f * Math.Min(26, speed);
        boot.VolumeDb = Gain(Effects) - 16 + .4f * Math.Min(26, speed);
        Play(boot, e.Point);
    }

    public void Tick()
    {
        var b = match.Ball;
        pressure = match.State == Phase.Play ? Math.Clamp((Math.Abs(b.P.X) - 25) / 22, 0, 1) : pressure * .995f;
        // Post or bar: the ball changes course sharply at the frame of the goal.
        if (last == Phase.Play && Math.Abs(b.P.X) > 52.2f && Math.Abs(b.P.Y) < 4.2f && match.State == Phase.Play &&
            System.Numerics.Vector2.Distance(lastVelocity, b.Velocity) > 11 && New(ref rang))
        {
            Play(metal, b.P, b.H);
            Rumble.Frame();
        }
        (lastVelocity, last) = (b.Velocity, match.State);
        foreach (var p in match.Players)
        {
            if (p.TouchTick == match.Tick && New(ref tapped[p.Id]))
            {
                boot.PitchScale = 1.3f;
                boot.VolumeDb = Gain(Effects) - 22;
                Play(boot, b.P);
            }
            if (p.LastAction == match.Tick && p.Contact == Touch.Tackle && New(ref tackled[p.Id]))
            {
                Play(tackle, b.P);
                Rumble.Tackle(p.Id);
            }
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
        if (blows > 0 && (blowIn -= dt) <= 0)
        {
            Play(whistle, blowAt, 1.7f);
            (blows, blowIn) = (blows - 1, .75);
        }
        cheer = Math.Max(0, cheer - dt);
        sigh = Math.Max(0, sigh - dt);
        float excitement = (float)Math.Max(Math.Min(1, cheer * .5), .55 * Math.Min(1, sigh));
        crowd.VolumeDb = Gain(Crowd) - 12 - 3 * duck + 6 * pressure + 5 * excitement;
        terrace.VolumeDb = Gain(Crowd) - 28 - 3 * duck + 9 * pressure + 19 * excitement;
        whistle.VolumeDb = Gain(Referee) - 12;
        metal.VolumeDb = net.VolumeDb = clap.VolumeDb = tackle.VolumeDb = Gain(Effects) - 7;
    }
}
