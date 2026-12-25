using System.Reflection;
using V = System.Numerics.Vector2;

namespace FootballSim.Tests;

// Situations the tests start from.
public static class Scenes
{
    // A match in which someone is at the controls of the home side and the kick-off may be taken.
    public static Match UnderWay(uint seed = 1)
    {
        var m = new Match(seed);
        while (m.State != Phase.Play) m.Step(new Command());
        return m;
    }

    // The referee has blown: let him deal with it until the restart is given.
    public static void Whistle(Match m)
    {
        Assert.Equal(Phase.Stopped, m.State);
        for (int i = 0; i < 1000 && m.State == Phase.Stopped; i++) m.Step(new Command());
    }

    // Home 9 with the ball at a point, everyone else out of the way on the touchline.
    public static Match Scene(int seed, float x, float y)
    {
        var m = new Match((uint)seed)
        {
            State = Phase.Play,
            Tick = 1199,
            Last = 9
        };
        foreach (var p in m.Players)
            p.P = new V(-40 + p.Id * 2, 25 + p.Team * 4);
        m.Players[11].P = new V(51, 0);
        m.Players[9].P = new V(x, y);
        m.Ball = new Ball
        {
            P = new V(x + .35f, y),
            H = .11f
        };
        return m;
    }

    // Player 9 faces carrier 12 head-on; carrier idles or dribbles toward him.
    public static Match Duel(bool moving, uint seed = 7)
    {
        var m = UnderWay(seed);
        foreach (var p in m.Players)
            if (p.Id != 9 && p.Id != 12) { p.P = new V(p.Id * 2 - 22, p.Id < 11 ? 31 : -31); p.Velocity = default; }
        m.Selected[1] = 12;
        m.Players[12].P = V.Zero; m.Players[12].Face = V.UnitX; m.Players[12].Velocity = default;
        m.Players[9].P = new V(1.4f, 0); m.Players[9].Face = -V.UnitX; m.Players[9].Velocity = default;
        m.Ball = new Ball { P = new V(.5f, 0), H = MathGame.R };
        m.GiveBall(12);
        for (int i = 0; i < 30; i++) m.Step(new Command(), moving ? new Command { Move = V.UnitX } : new Command());
        return m;
    }

    public static readonly V[] Mates = { new(12, 10), new(12, -10), new(-12, 2), new(14, 0), new(6, 18) };

    public static Match Carrier(uint seed, V at)
    {
        var m = UnderWay(seed);
        foreach (var p in m.Players)
            if (p.Id != 9) { p.P = new V(p.Id * 3 - 33, p.Id < 11 ? 33 : -33); p.Velocity = default; }
        // Five outfield team-mates at known places, opponents parked out of every lane.
        for (int i = 0; i < Mates.Length; i++) { m.Players[1 + i].P = Mates[i] + at; m.Players[1 + i].Velocity = default; }
        var c = m.Players[9];
        c.P = at; c.Face = V.UnitX; c.Velocity = default;
        m.Selected[0] = 9;
        m.Ball = new Ball { P = at + c.Face * .5f, H = MathGame.R };
        for (int i = 0; i < 30 && m.Carrier != 9; i++) m.Step(new Command(), new Command());
        // Open play, not the kick-off any more.
        m.GiveBall(9);
        return m;
    }

    // Somebody who runs about, passes, shoots, tackles and tries things.
    public static Command Hands(Random dice, ref Command held)
    {
        if (dice.Next(20) == 0) held.Move = MathGame.Limit(new V(dice.NextSingle() * 2 - 1, dice.NextSingle() * 2 - 1), 1);
        if (dice.Next(40) == 0) held.Sprint = !held.Sprint;
        if (dice.Next(90) == 0) held.Contain = !held.Contain;
        var c = held;
        if (dice.Next(45) == 0) (c.Action, c.Power) = ((Act)dice.Next(1, 10), dice.NextSingle());
        if (dice.Next(200) == 0) (c.Trick, c.Look) = ((Trick)dice.Next(1, 8), MathGame.Unit(new V(dice.NextSingle() - .5f, dice.NextSingle() - .5f)));
        if (dice.Next(400) == 0) c.Call = (Call)dice.Next(1, (int)Call.Join + 1);
        if (dice.Next(3) == 0) c.Style = (Style)dice.Next(0, 7);
        (c.GiveGo, c.Press, c.Pull, c.Rush, c.Jockey) = (dice.Next(9) == 0, dice.Next(9) == 0, dice.Next(40) == 0, dice.Next(60) == 0, dice.Next(9) == 0);
        c.Skip = dice.Next(60) == 0;
        return c;
    }

    // Where a ball gets to the goal line, just before it could touch the frame.
    public static (float Y, float H) AtGoal(Ball ball)
    {
        for (int i = 0; i < 400; i++)
        {
            ball.Step();
            if (Math.Abs(ball.P.X) >= MathGame.End - .3f) return (ball.P.Y, ball.H);
        }
        return (99, 0);
    }

    public static void Invoke(Match m, string name, params object[] args) =>
        typeof(Match).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(m, args);
}
