using Godot;
using FootballSim;
using System;
using System.Collections.Generic;
using System.Linq;
using V = System.Numerics.Vector2;

// Every row of the tables in docs/guide.md, on the keyboard and on a gamepad.
internal sealed partial class Scenarios
{
    private void Buttons()
    {
        foreach (bool gamepad in new[] { false, true })
        {
            GD.Print(gamepad ? "Buttons of the gamepad" : "Keys");
            Controls.Pretended = gamepad ? [0] : null;
            Resumed();
            WithTheBall();
            Defending();
            DeadBall();
            FromTheSpot();
            Breaks();
        }
        Controls.Pretended = null;
    }

    private readonly Controls side = new(false);

    // Presses the buttons step by step and returns the orders of each tick. The match itself stands by, or plays along.
    private List<Command> Press(bool along, params (int Ticks, Button[] Held)[] steps)
    {
        var orders = new List<Command>();
        foreach (var (ticks, held) in steps)
        {
            Hold(side, held);
            for (int i = 0; i < ticks; i++)
            {
                var c = side.Read(false, m);
                orders.Add(c);
                m.Step(along ? c : default(Command));
            }
        }
        return orders;
    }

    private void Ready()
    {
        Hold(side);
        side.Clear();
        if (side.Read(false, m) is not { Action: Act.None, Trick: Trick.None }) throw new InvalidOperationException("An order without a button");
    }

    // Back from the menu: what was pressed there means nothing in the match, neither while it is held nor when it is let go.
    private void Resumed()
    {
        foreach (Button[] held in new Button[][] { [], [Button.Pass], [Button.Shoot], [Button.Switch], [Button.Press], [Button.Switch, Button.Press] })
        {
            Arena();
            Hold(side, held);
            side.Clear();
            var orders = Press(false, (6, held), (6, []));
            Check(orders.All(o => o.Action == Act.None && o.Trick == Trick.None), $"after a pause with {(held.Length == 0 ? "nothing" : string.Join(" and ", held))} held: {string.Join(" ", orders.Select(o => o.Action).Where(a => a != Act.None).DefaultIfEmpty())}");
        }
    }

    private void WithTheBall()
    {
        List<Command> Sequence(params (int Ticks, Button[] Held)[] steps)
        {
            Arena();
            Ready();
            return Press(false, [.. steps, (8, [])]);
        }
        List<Command> Play(int hold, params Button[] held) => Sequence((hold, held));
        // The order given, and the style in which it was finally asked for.
        void Gives(string what, List<Command> orders, Act act, Style style = Style.Normal, Trick trick = Trick.None)
        {
            var c = orders.Find(o => o.Action != Act.None || o.Trick != Trick.None);
            var last = orders.LastOrDefault(o => o.Style != Style.Normal).Style;
            Check(c.Action == act && last == style && c.Trick == trick, $"{what}: {c.Action} {last} {c.Trick}");
        }
        Check(Play(6, Button.Up)[3].Move.Y > .9f && Play(6, Button.Down)[3].Move.Y < -.9f && Play(6, Button.Left)[3].Move.X < -.9f && Play(6, Button.Right)[3].Move.X > .9f, "left stick: moves in four directions");
        Check(Play(6, Button.Sprint)[3].Sprint && Play(6, Button.Shield)[3].Jockey, "RT sprints, LT shields");
        Gives("A", Play(6, Button.Pass), Act.Pass);
        Gives("B", Play(6, Button.Shoot), Act.Shoot);
        Gives("X", Play(6, Button.Cross), Act.Loft);
        Gives("Y", Play(6, Button.Through), Act.Through);
        Gives("LB", Play(6, Button.Switch), Act.Switch);
        float Hard(int hold) => Play(hold, Button.Shoot).Find(o => o.Action == Act.Shoot).Power;
        Check(Hard(Controls.FullCharge) > .98f && Hard(6) < .5f, $"holding longer shoots harder ({Hard(6):F2}, {Hard(Controls.FullCharge):F2})");
        Check(Play(6, Button.Switch, Button.Pass).Exists(o => o.GiveGo && o.Action == Act.Pass), "LB + A runs on for the return");
        Gives("RB + A", Play(6, Button.Press, Button.Pass), Act.Pass, Style.Driven);
        Gives("RB + X", Play(6, Button.Press, Button.Cross), Act.Loft, Style.Driven);
        Gives("RB + Y", Play(6, Button.Press, Button.Through), Act.Through, Style.Driven);
        Gives("LB + X", Play(6, Button.Switch, Button.Cross), Act.Cross);
        Gives("LB + Y", Play(6, Button.Switch, Button.Through), Act.Through, Style.Chip);
        Gives("LB + RB + Y", Play(6, Button.Switch, Button.Press, Button.Through), Act.Through, Style.Power);
        Gives("X twice", Sequence((6, [Button.Switch, Button.Cross]), (1, [Button.Switch]), (3, [Button.Switch, Button.Cross])), Act.Cross, Style.Low);
        Gives("X three times", Sequence((4, [Button.Switch, Button.Cross]), (1, [Button.Switch]), (2, [Button.Switch, Button.Cross]), (1, [Button.Switch]), (2, [Button.Switch, Button.Cross])), Act.Cross, Style.Ground);
        Gives("RB + B", Play(6, Button.Press, Button.Shoot), Act.Shoot, Style.Finesse);
        Gives("LB + B", Play(6, Button.Switch, Button.Shoot), Act.Shoot, Style.Chip);
        Gives("LB + RB + B", Play(6, Button.Switch, Button.Press, Button.Shoot), Act.Shoot, Style.Power);
        Gives("B then B", Sequence((6, [Button.Shoot]), (1, []), (3, [Button.Shoot])), Act.Shoot, Style.Low);
        Gives("RB + B then B", Sequence((6, [Button.Press, Button.Shoot]), (1, [Button.Press]), (3, [Button.Press, Button.Shoot])), Act.Shoot, Style.Low);
        Gives("B then A", Sequence((6, [Button.Shoot]), (4, [Button.Shoot, Button.Pass])), Act.None, trick: Trick.FakeShot);
        Gives("X then A", Sequence((6, [Button.Switch, Button.Cross]), (4, [Button.Cross, Button.Pass])), Act.None, trick: Trick.FakeShot);
        Gives("right stick flicked sideways", Play(6, Button.LookUp), Act.None, trick: Trick.Feint);
        Gives("right stick held sideways", Play(40, Button.LookUp), Act.None, trick: Trick.Roll);
        Gives("right stick up", Play(6, Button.LookRight), Act.None, trick: Trick.Stepover);
        Gives("right stick down", Play(6, Button.LookLeft), Act.None, trick: Trick.Drag);
        Gives("LB + right stick", Play(6, Button.Switch, Button.LookUp), Act.None, trick: Trick.Spin);
        Gives("RT + right stick", Play(6, Button.Sprint, Button.LookRight), Act.None, trick: Trick.Knock);
        Gives("RB tapped", Play(6, Button.Press), Act.Support);
        // The ball on its way to him.
        Arena();
        m.Players[9].P = new V(10, 0);
        m.Ball = new Ball { P = V.Zero, H = MathGame.R, Velocity = new V(14, 0) };
        m.GiveBall(9);
        m.Step(new Command { Action = Act.Pass, Power = .5f });
        Ready();
        for (int i = 0; i < 90 && m.Carrier >= 0; i++) m.Step(default(Command));
        Check(m.Carrier < 0 && Press(false, (20, [Button.Press]))[^1].Press, "RB held as the ball arrives lets it run");
        // The D-pad: a page of four tactics behind up and down.
        Button[] ways = [Button.TacticUp, Button.TacticLeft, Button.TacticDown, Button.TacticRight];
        Call Asked(params Button[] taps) => Sequence([.. taps.SelectMany(t => new (int, Button[])[] { (2, [t]), (2, []) })]).Find(o => o.Call != Call.None).Call;
        Check(Asked(Button.TacticLeft) == Call.Calmer && Asked(Button.TacticRight) == Call.Bolder, "D-pad left and right: more cautious, more attacking");
        var up = ways.Select(w => Asked(Button.TacticUp, w)).ToArray();
        var downwards = ways.Select(w => Asked(Button.TacticDown, w)).ToArray();
        Check(up.SequenceEqual([Call.Trap, Call.Swap, Call.Hunt, Call.Join]), $"D-pad up: {string.Join(", ", up)}");
        Check(downwards.SequenceEqual([Call.Counter, Call.Possession, Call.Pressure, Call.LongBall]), $"D-pad down: {string.Join(", ", downwards)}");
    }

    private void Defending()
    {
        // An opponent brings the ball towards the man at the controls.
        void Meet()
        {
            Arena();
            var (p, opponent) = (m.Players[m.Selected[0]], m.Players[20]);
            (opponent.P, opponent.Face, opponent.Velocity) = (p.P + new V(6, 0), -V.UnitX, new V(-3, 0));
            (p.Face, p.Velocity) = (V.UnitX, new V(4, 0));
            m.Ball = new Ball { P = opponent.P - V.UnitX * .6f, H = MathGame.R, Velocity = opponent.Velocity };
            m.GiveBall(20);
        }
        List<Command> Defend(params (int Ticks, Button[] Held)[] steps)
        {
            Meet();
            Ready();
            return Press(false, [.. steps, (3, [])]);
        }
        bool Holds(Func<Command, bool> what, params Button[] held) => what(Defend((4, held))[2]);
        Check(Holds(c => c.Contain, Button.Pass) && Holds(c => c.Press, Button.Press) && Holds(c => c.Rush, Button.Through) && Holds(c => c.Jockey, Button.Shield) && Holds(c => c.Sprint, Button.Sprint),
            "A contains, RB sends a second man, Y calls the keeper, LT jockeys, RT sprints");
        Check(Defend((3, [Button.Shoot])).Exists(c => c.Action == Act.Tackle), "B tackles");
        Check(Defend((22, [Button.Shoot]))[^4].Pull && !Defend((3, [Button.Shoot])).Exists(c => c.Pull), "B held pulls the shirt, B tapped does not");
        Check(Defend((2, [Button.Switch])).Exists(c => c.Action == Act.Switch), "LB changes the player");
        Check(Defend((6, [Button.LookUp])).Exists(c => c.Action == Act.Switch && c.Look.Y > .9f), "the right stick changes to the player that way");
        // With the match playing along: he slides, and the second press gets him up sooner.
        int Lying(bool again)
        {
            Meet();
            Ready();
            int who = m.Selected[0];
            bool Down() => m.Players[who].Slide > 0 || m.Players[who].Grounded(m.Tick);
            Press(true, (2, [Button.Cross]), (30, []));
            Check(Down(), "X slides");
            int ticks = 0;
            for (; ticks < 400 && Down(); ticks++) Press(true, (1, again && ticks < 2 ? [Button.Cross] : []));
            return ticks;
        }
        int slow = Lying(false), quick = Lying(true);
        Check(quick < slow - 10, $"X again gets him up early, after {quick} ticks instead of {slow}");
    }

    private void DeadBall()
    {
        void Place(Phase kind, V spot, int team = 0)
        {
            Arena();
            m.Stage(kind, team, spot);
            Ready();
            for (int i = 0; i < 2000 && !m.Placed; i++) Press(true, (1, []));
        }
        V near = new(30, 5), wide = new(36, 24);
        Place(Phase.FreeKick, near);
        var before = m.Routine;
        Press(true, (30, [Button.Up]));
        Check(m.Routine.Mark.Y > before.Mark.Y + .5f, "free kick: the left stick aims");
        Press(true, (30, [Button.LookUp]), (30, [Button.LookLeft]));
        Check(Math.Abs(m.Routine.Angle - before.Angle) > .1f && m.Routine.Back > before.Back + .2f, "the right stick moves the start of the run-up");
        // Before the ball is gone the order is kept with the taker, who runs up.
        Command Taken(Phase kind, V spot, params Button[] held)
        {
            Place(kind, spot);
            Press(true, (8, held), (4, []));
            return m.Routine.Order;
        }
        var (shot, hard) = (Taken(Phase.FreeKick, near, Button.Shoot), Taken(Phase.FreeKick, near, Button.Switch, Button.Shoot));
        Check(shot.Action == Act.Shoot && shot.Style == Style.Normal && hard.Action == Act.Shoot && hard.Style != Style.Normal, $"B shoots, LB + B shoots hard ({hard.Style})");
        float bend = m.Routine.Curl;
        Press(true, (12, [Button.Up]));
        Check(m.Routine.Running && Math.Abs(m.Routine.Curl - bend) > .1f, "the left stick bends the ball during the run-up");
        foreach (var kind in new[] { Phase.FreeKick, Phase.Corner })
        {
            V spot = kind == Phase.Corner ? new(MathGame.End - .45f, 33.55f) : wide;
            string name = kind == Phase.Corner ? "corner" : "wide free kick";
            Check(Taken(kind, spot, Button.Cross).Action is Act.Cross or Act.Loft && Taken(kind, spot, Button.Pass).Action == Act.Pass, $"{name}: X crosses, A plays it short");
            Place(kind, spot);
            Press(true, (4, [Button.Shield]));
            bool called = m.Routine.Short >= 0;
            Press(true, (3, [Button.Switch]), (4, []));
            Check(called && m.Routine.Caller >= 0 && m.Selected[0] == m.Routine.Caller, $"{name}: LT calls a man short, LB takes over a man in the box");
        }

        // The other side's free kick: the wall.
        Place(Phase.FreeKick, -near, 1);
        Press(true, (20, [Button.Shield]));
        float left = m.Routine.Across;
        Press(true, (40, [Button.Sprint]));
        Check(left > .05f && m.Routine.Across < left - .1f, "wall: LT and RT move it sideways");
        Press(true, (30, [Button.Press]));
        Check(m.Routine.Creep > .05f, "RB creeps forward");
        Press(true, (2, [Button.Pass]));
        Check(m.Routine.Charge, "A sends a man out");
        Press(true, (2, [Button.Through]));
        float leap = 0;
        for (int i = 0; i < 60; i++)
        {
            Press(true, (1, []));
            for (int k = 1; k < 11; k++) leap = Math.Max(leap, Match.Rise(m.Players[k], m.Tick));
        }
        Check(leap > .2f, $"Y jumps ({leap:F2} m)");
    }

    private void FromTheSpot()
    {
        void Place(int team)
        {
            Arena();
            m.Stage(Phase.Penalty, team, default);
            Ready();
            Press(true, (70, []));
        }
        Place(0);
        var before = m.Routine;
        Press(true, (30, [Button.LookUp]), (30, [Button.LookLeft]));
        Check(Math.Abs(m.Routine.Angle - before.Angle) > .1f && Math.Abs(m.Routine.Back - before.Back) > .2f, "penalty: the right stick chooses the run-up");
        // How long he takes to the ball.
        int Reaches(params Button[] pace)
        {
            Place(0);
            Press(true, (10, [Button.Right]));
            Press(true, (6, [.. pace, Button.Shoot]));
            for (int i = 0; i < 700; i++)
            {
                if (m.Ball.Velocity.X > 5) return i;
                Press(true, (1, pace));
            }
            return 999;
        }
        int walk = Reaches(), slow = Reaches(Button.Shield), quick = Reaches(Button.Sprint);
        Check(walk < 700 && slow > walk + 5 && quick < walk - 5, $"left stick forward starts it and B shoots, LT slows it, RT speeds it up ({walk}, {slow}, {quick} ticks)");
        Place(0);
        Press(true, (1, [Button.Shoot]), (12, [Button.Shoot, Button.Up]));
        Check(m.Routine.Mark.Y > .5f, "the left stick aims");
        // The keeper.
        Place(1);
        var keeper = m.Players[0];
        float place = keeper.P.Y;
        Press(true, (40, [Button.Up]));
        Check(keeper.P.Y > place + .1f, "the keeper moves with the left stick");
        bool dived = false;
        for (int i = 0; i < 1500 && !dived && m.State == Phase.Penalty; i++)
        {
            Press(true, (1, [Button.LookUp]));
            dived = keeper.DiveTick > m.Tick - 60 && keeper.DiveTick > 0;
        }
        Check(dived, "and dives with the right one");
    }

    // What ends a scene and what stops a match goes through the game itself.
    private void Breaks()
    {
        Arena();
        m.Stage(Phase.Corner, 0, new(MathGame.End - .45f, 33.55f));
        bool pad = Controls.Pretended != null;
        Game.Prepare(7);
        Game.Enter(Game.Stage.Live);
        Game.GetViewport().PushInput(pad ? new InputEventJoypadButton { ButtonIndex = JoyButton.Start, Pressed = true } : new InputEventKey { Keycode = Key.Escape, Pressed = true });
        Check(Game.stage == Game.Stage.Paused, pad ? "Start pauses" : "Escape pauses");
        m = Game.match;
        while (m.State != Phase.Interval) m.Step(default(Command), null);
        Ready();
        int rest = m.Break;
        Press(true, (3, []), (3, [Button.Pass]));
        Check(m.State != Phase.Interval || m.Break < rest - 100, "A cuts a break short");
        Hold(side);
        Game.Enter(Game.Stage.Menu);
    }
}
