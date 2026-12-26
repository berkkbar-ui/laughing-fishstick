using Godot;
using FootballSim;
using System;

// The next touch of the ball by one player: when, with which foot, and where the ball lies then, seen from his body.
internal readonly record struct Meeting(int Tick, int Foot, int Kind, Vector3 Ball)
{
    public static Meeting Of(Player p, Match m)
    {
        var to = m.Ball.P - p.P;
        return new(m.Tick, p.TouchFoot, p.TouchKind, new(to.X * p.Face.Y - to.Y * p.Face.X, m.Ball.H, -(to.X * p.Face.X + to.Y * p.Face.Y)));
    }
}

// What somebody is about to do without having planned it: a save, a header, a ball off the chest or a block, and where he meets the ball.
internal readonly record struct Deed(int Tick, Touch Contact, Vector3 Ball)
{
    public static Deed? Of(Player p, Match m) => p.LastAction != m.Tick ? null : p.Contact switch
    {
        Touch.Save => new(m.Tick, Touch.Save, new(p.SaveX, p.SaveH, -p.SaveY)),
        Touch.Header or Touch.Chest or Touch.Block => new(m.Tick, p.Contact, new(m.Ball.P.X, m.Ball.H, -m.Ball.P.Y)),
        _ => null
    };
}

// Plays a copy of the match a little ahead of the real one, so that a boot is on its way before the ball is touched. Whoever
// steers may do something else than hold his course: then nothing comes of it and the boot swings back.
internal sealed class Foresight
{
    // Ticks looked ahead.
    public const int Ahead = 14;
    // Ticks from one look to the next.
    private const int Every = 2;
    private readonly Meeting[] next = new Meeting[22];
    private readonly Deed[] deeds = new Deed[22];
    private readonly System.Numerics.Vector2[] pace = new System.Numerics.Vector2[22];
    private Match? copy;
    // Looking ahead takes most of the time of a tick, which a check that only searches a match can save.
    public bool Blind;

    public void Look(Match match, Command? home, Command? away)
    {
        if (match.State != Phase.Play || Blind)
        {
            Array.Clear(next);
            Array.Clear(deeds);
            foreach (var p in match.Players) pace[p.Id] = p.Velocity;
            return;
        }
        if (match.Tick % Every != 0) return;
        if (copy == null) copy = match.Snapshot(); else copy.Restore(match);
        Array.Clear(next);
        Array.Clear(deeds);
        var (h, a) = (Held(home), Held(away));
        for (int i = 0; i < Ahead && copy.State == Phase.Play; i++)
        {
            copy.Step(h, a);
            foreach (var p in copy.Players)
            {
                if (p.TouchTick == copy.Tick && next[p.Id].Tick == 0) next[p.Id] = Meeting.Of(p, copy);
                if (deeds[p.Id].Tick == 0 && Deed.Of(p, copy) is Deed deed) deeds[p.Id] = deed;
            }
        }
        foreach (var p in copy.Players) pace[p.Id] = p.Velocity;
    }

    public void CopyTo(Foresight other)
    {
        next.CopyTo(other.next, 0);
        deeds.CopyTo(other.deeds, 0);
        pace.CopyTo(other.pace, 0);
    }

    // The first touch after a tick, if one is in sight.
    public Meeting? Next(int player, int tick) => next[player].Tick > tick ? next[player] : null;

    public Deed? Coming(int player, int tick) => deeds[player].Tick > tick ? deeds[player] : null;

    // His velocity as far ahead as this looks.
    public System.Numerics.Vector2 Pace(int player) => pace[player];

    // What somebody goes on doing: the sticks and the held buttons, but no press again.
    private static Command? Held(Command? given) => given is Command c ? Wire.Unpack(Wire.Held(Wire.Pack(c))) : null;
}
