using Godot;
using FootballSim;
using System;
using V = System.Numerics.Vector2;

// The buttons of one player, laid out like a gamepad. The rows of the settings menu follow this order.
internal enum Button
{
    Pass, Shoot, Cross, Through, Switch, Press, Sprint, Shield, Up, Left, Down, Right, LookUp, LookLeft, LookDown, LookRight,
    TacticUp, TacticLeft, TacticDown, TacticRight
}

// Turns the buttons of one player into a Command per tick, with the control scheme of the FIFA series:
//   attack   A pass, X lob or cross, Y through ball, B shot or, in the own half, a clearance. Held longest goes furthest.
//            RB + A driven pass, RB + X bouncing lob, RB + Y threaded through ball, RB + B finesse shot
//            LB + A pass and go, LB + X early cross, LB + Y lofted through ball, LB + B chip
//            LB + RB + Y threaded and lofted, LB + RB + B power shot
//            B twice keeps any shot or header down, X twice crosses low, X three times along the ground, B or X then A a fake
//            LB alone sends a team-mate on a run, RB alone asks one to come short, RB held lets the ball run through
//            LT shields the ball, LT + RT runs with it facing the man
//   skills   right stick flicked sideways a feint, held sideways a ball roll, up a stepover, down a drag back, LB + any a spin,
//            RT + any a long touch that way
//   defence  A contain, B tackle, held it pulls the shirt, X slide and again to get up, Y call the keeper out, LB change player,
//            RB second man presses, LT jockey, LT + RT jockey at a run, right stick change player in that direction
//   keeper   A throw, X or B kick, Y ball to feet, with RB hard and flat
//   dead ball  left stick aims, right stick moves the start of the run-up, B shot, LB + B driven, X cross, A short, LT calls a man
//            short, LB takes over a man in the box. During the run-up the left stick bends the ball
//   wall     Y jumps, A sends a man out, RB creeps forward, LT and RT move across
//   penalty  right stick chooses the run-up, left stick forward starts it and then aims, LT holds back, RT sprints, B shoots: held longer it goes
//            harder and higher, held too long the aim is gone.
//            The keeper moves with the left stick and dives with the right one
//   D-pad    left and right the mentality, up and down open the quick tactics
// RT sprints. A kick pressed before the ball arrives is played first time.
internal sealed class Controls(bool away)
{
    public const int FullCharge = 54;
    private const int Count = 20, Flick = 22;
    // How soon a button has to be pressed again to change a kick, and how long the tactics stay open.
    private const int Again = 60, Open = 300;
    private static readonly JoyButton[] PadButtons = [JoyButton.A, JoyButton.B, JoyButton.X, JoyButton.Y, JoyButton.LeftShoulder, JoyButton.RightShoulder];
    private static readonly JoyButton[] Cross = [JoyButton.DpadUp, JoyButton.DpadLeft, JoyButton.DpadDown, JoyButton.DpadRight];
    // The quick tactics behind up and down, in the order up, left, down, right.
    private static readonly Call[][] Calls = [[Call.Trap, Call.Swap, Call.Hunt, Call.Join], [Call.Counter, Call.Possession, Call.Pressure, Call.LongBall]];
    // The home side plays on the letters, the away side on the number pad.
    public readonly Key[] Bindings = away
        ? [Key.Kp2, Key.Kp6, Key.Kp4, Key.Kp8, Key.Kp7, Key.Kp9, Key.Kp0, Key.KpPeriod, Key.Up, Key.Left, Key.Down, Key.Right, Key.Home, Key.Delete, Key.End, Key.Pagedown, Key.KpDivide, Key.KpMultiply, Key.KpSubtract, Key.KpAdd]
        : [Key.K, Key.L, Key.J, Key.I, Key.U, Key.O, Key.Shift, Key.Space, Key.W, Key.A, Key.S, Key.D, Key.T, Key.F, Key.G, Key.H, Key.Key1, Key.Key2, Key.Key3, Key.Key4];
    private readonly bool[] held = new bool[Count], before = new bool[Count];
    private ActionBuffer buffer;
    private int charge, looking, crossed, taps, pressing, holding, open;
    private Act charging = Act.None;
    private Style style;
    private float released;
    private bool go, combined, turning, knocking, alone, spent, fresh;
    private Call[]? page;
    private V look;
    public Assist Assist = Assist.Assisted;
    // The side it plays: online the first player may have the away side.
    public int Team = away ? 1 : 0;
    // Whether a gamepad was the last thing in this player's hands.
    public bool Gamepad { get; private set; }
    public float Power => charge / (float)FullCharge;
    // The kick that is being charged. Until there is one, a pass is what most people have in mind.
    public Act Meant => charging == Act.None ? Act.Pass : charging;
    public V Aim { get; private set; }
    // The shot being charged, as Send would give it. Power is .34 before the button is pressed.
    public Command Shot => charging == Act.Shoot || buffer.Pending == Act.Shoot
        ? new() { Power = .34f + .66f * (charging == Act.Shoot ? Power : released), Style = style } : new() { Power = .34f };
    // The quick tactics on offer while the menu of the D-pad is open.
    public Call[]? Offer => page;

    // Stands for the gamepads that are connected while the tests play without any.
    internal static Godot.Collections.Array<int>? Pretended;

    internal static JoyButton OnPad(Button b) => (int)b < PadButtons.Length ? PadButtons[(int)b] : b >= Button.TacticUp ? Cross[b - Button.TacticUp] : JoyButton.Invalid;

    // Which gamepad is this player's, or -1.
    internal int Pad(bool shared)
    {
        var ids = Pretended ?? Input.GetConnectedJoypads();
        // A single gamepad belongs to the away side when two play.
        if (ids.Count == 0 || shared && !away && ids.Count == 1) return -1;
        return ids[away && ids.Count > 1 ? 1 : 0];
    }

    private bool Held(Button b) => held[(int)b];
    private bool Pressed(Button b) => held[(int)b] && !before[(int)b];
    private bool Released(Button b) => !held[(int)b] && before[(int)b];

    private static float Axis(int pad, JoyAxis axis) => pad < 0 ? 0 : Input.GetJoyAxis(pad, axis);

    private static V Stick(int pad, JoyAxis x, JoyAxis y)
    {
        var stick = new V(Axis(pad, x), -Axis(pad, y));
        return stick.Length() < .18f ? default : stick;
    }

    public void Clear()
    {
        charge = looking = crossed = taps = pressing = holding = 0;
        charging = Act.None;
        buffer.Clear();
        look = default;
        page = null;
        go = turning = knocking = alone = spent = false;
        Gamepad = Prompts.Pad;
        // A button still down from a menu counts neither as pressed nor, once it is let go, as released.
        fresh = combined = true;
    }

    // The ball has been played: whatever was still pending for it is dropped.
    public void Played(Touch touch)
    {
        if (touch is not (Touch.Laces or Touch.Instep or Touch.Header or Touch.Tackle)) return;
        charge = 0;
        charging = Act.None;
        spent = false;
        buffer.Clear();
    }

    // shared: two people play on this machine. steer turns the stick when the camera stands behind a set piece.
    public Command Read(bool shared, Match match, Func<V, V>? steer = null)
    {
        int pad = Pad(shared), team = Team;
        held.CopyTo(before, 0);
        bool keys = false, buttons = Axis(pad, JoyAxis.TriggerRight) > .4f || Axis(pad, JoyAxis.TriggerLeft) > .4f || Stick(pad, JoyAxis.LeftX, JoyAxis.LeftY) != default;
        for (int i = 0; i < Count; i++)
        {
            var button = OnPad((Button)i);
            bool key = Input.IsKeyPressed(Bindings[i]), pressed = pad >= 0 && button != JoyButton.Invalid && Input.IsJoyButtonPressed(pad, button);
            held[i] = key || pressed;
            keys |= key;
            buttons |= pressed;
        }
        if (keys != buttons) Gamepad = buttons;
        held[(int)Button.Sprint] |= Axis(pad, JoyAxis.TriggerRight) > .4f;
        held[(int)Button.Shield] |= Axis(pad, JoyAxis.TriggerLeft) > .4f;
        if (fresh) held.CopyTo(before, 0);
        fresh = false;
        float Key(Button b) => Held(b) ? 1 : 0;
        V move = MathGame.Limit(Stick(pad, JoyAxis.LeftX, JoyAxis.LeftY) + new V(Key(Button.Right) - Key(Button.Left), Key(Button.Up) - Key(Button.Down)), 1);
        V right = MathGame.Limit(Stick(pad, JoyAxis.RightX, JoyAxis.RightY)
            + new V(Key(Button.LookRight) - Key(Button.LookLeft), Key(Button.LookUp) - Key(Button.LookDown)), 1);
        if (steer != null) (move, right) = (steer(move), steer(right));
        Aim = move;
        crossed++;
        pressing = Held(Button.Press) ? pressing + 1 : 0;
        holding = Held(Button.Shoot) ? holding + 1 : 0;
        var order = new Command { Move = move, Sprint = Held(Button.Sprint), Jockey = Held(Button.Shield), Assist = Assist, Call = Tactics() };
        // Nobody but the taker and the wall has anything to do while the ball is dead.
        bool dead = match.State is Phase.Throw or Phase.Corner or Phase.GoalKick or Phase.FreeKick || match.Placed, ours = match.Last / 11 == team;
        bool penalty = match.State is Phase.Penalty or Phase.Shootout;
        // While the ball is out of play, sprint and pass bring on the substitute that the picture offers.
        if (match.Halted && Held(Button.Sprint) && Pressed(Button.Pass) && match.Fresher(team) is (>= 0 and var tired, var bench))
        {
            var change = Match.Bring(bench, match.Players[tired].Spot);
            (order.Call, order.Power) = (change.Call, change.Power);
            return order;
        }
        if (match.State != Phase.Play && !dead && !penalty)
        {
            // The same button that confirms in the menus cuts a stoppage short.
            order.Skip = Pressed(Button.Pass);
            return order;
        }
        if (Pressed(Button.Switch)) combined = false;
        // The run-up and the keeper's dive follow the right stick itself.
        if (dead && ours || penalty) order.Look = right;
        if (penalty)
        {
            if (match.PenaltyTeam == team) FromSpot(ref order, match);
            return order;
        }
        bool defending = dead ? !ours : match.Carrier >= 0 && match.Players[match.Carrier].Team != team;
        if (defending) Defend(ref order, right, dead);
        else if (match.State == Phase.Play)
        {
            Strike(ref order, match, Button.Pass, Button.Through);
            if (!dead) Attack(ref order, right, match, team);
            if (Released(Button.Switch) && !combined) buffer.Queue(Act.Switch);
        }
        return Send(order, match.State == Phase.Play);
    }

    // Left and right on the D-pad change the mentality at once. Up and down offer four tactics each.
    private Call Tactics()
    {
        if (page != null && --open <= 0) page = null;
        for (int i = 0; i < 4; i++)
        {
            if (!Pressed(Button.TacticUp + i)) continue;
            if (page != null)
            {
                var call = page[i];
                page = null;
                return call;
            }
            if (i is 1 or 3) return i == 1 ? Call.Calmer : Call.Bolder;
            page = Calls[i / 2];
            open = Open;
        }
        return Call.None;
    }

    private void Defend(ref Command order, V right, bool dead)
    {
        charging = Act.None;
        charge = 0;
        order.Contain = Held(Button.Pass);
        order.Press = Held(Button.Press);
        order.Rush = dead ? Pressed(Button.Through) : Held(Button.Through);
        order.Pull = holding > 14;
        if (Pressed(Button.Switch)) buffer.Queue(Act.Switch);
        if (Flicked(right, out V way, out _))
        {
            order.Look = way;
            buffer.Queue(Act.Switch);
        }
        if (dead) return;
        if (Pressed(Button.Shoot)) buffer.Queue(Act.Tackle);
        if (Pressed(Button.Cross)) buffer.Queue(Act.Slide);
    }

    // The kick buttons: which kick, how it is modified, and how hard.
    private void Strike(ref Command order, Match match, Button first, Button last)
    {
        var self = match.Players[match.Selected[Team]];
        bool lb = Held(Button.Switch), rb = Held(Button.Press);
        for (var b = first; b <= last; b++)
        {
            if (!Pressed(b)) continue;
            if (lb) combined = true;
            var under = self.Kicking(match.Tick) ? self.KickAct : charging;
            if (b == Button.Pass && under is Act.Shoot or Act.Cross or Act.Loft && match.State == Phase.Play && !match.Placed)
            {
                // Pass during another kick: that one was a bluff.
                charging = Act.None;
                charge = 0;
                buffer.Clear();
                order.Trick = Trick.FakeShot;
                order.Look = order.Move;
                return;
            }
            if (b == Button.Shoot && (under == Act.Shoot || buffer.Pending == Act.Shoot))
            {
                order.Style = style = Style.Low;
                continue;
            }
            bool wide = Crossing(match, self) || lb;
            if (b == Button.Cross && crossed < Again && taps > 0)
            {
                crossed = 0;
                order.Style = style = ++taps == 2 ? Style.Low : Style.Ground;
                continue;
            }
            taps = b == Button.Cross && wide ? 1 : 0;
            crossed = 0;
            buffer.Clear();
            charge = 0;
            charging = b switch { Button.Shoot => Act.Shoot, Button.Through => Act.Through, Button.Cross => wide ? Act.Cross : Act.Loft, _ => Act.Pass };
            style = Style.Normal;
            go = false;
        }
        if (charging == Act.None)
        {
            if (buffer.Remaining == 0) charge = 0;
            return;
        }
        // The shoulder buttons count at any time while the kick is charged.
        if (lb) combined = true;
        if ((lb || rb) && style is not (Style.Low or Style.Ground))
            style = charging switch
            {
                Act.Shoot => lb && rb ? Style.Power : lb ? Style.Chip : Style.Finesse,
                Act.Through => lb && rb ? Style.Power : lb ? Style.Chip : Style.Driven,
                Act.Cross => style,
                _ => rb ? Style.Driven : style
            };
        go |= charging == Act.Pass && lb;
        var button = charging switch { Act.Shoot => Button.Shoot, Act.Through => Button.Through, Act.Pass => Button.Pass, _ => Button.Cross };
        if (++charge < FullCharge && Held(button)) return;
        released = Power;
        buffer.Queue(charging);
        charging = Act.None;
    }

    // A penalty: the press starts the run-up, on which the power grows for as long as the button is held. Held on beyond that it spoils the aim.
    // Pressed once more it keeps the ball down.
    private void FromSpot(ref Command order, Match match)
    {
        if (Pressed(Button.Shoot))
        {
            if (spent) order.Style = Style.Low;
            else (charging, charge, style) = (Act.Shoot, 0, Style.Normal);
        }
        if (charging != Act.Shoot) return;
        bool lb = Held(Button.Switch), rb = Held(Button.Press);
        if (lb || rb) style = lb && rb ? Style.Power : lb ? Style.Chip : Style.Finesse;
        if (match.Routine.Running) charge = Math.Min(charge + 1, FullCharge);
        (order.Action, order.Power, order.Style) = (Act.Shoot, .34f + .66f * Power, style);
        if (Held(Button.Shoot)) return;
        charging = Act.None;
        spent = true;
    }

    private void Attack(ref Command order, V right, Match match, int team)
    {
        var self = match.Players[match.Selected[team]];
        bool lb = Held(Button.Switch), idle = charging == Act.None && buffer.Remaining == 0;
        // RB by itself: tapped it asks for support, held it lets the ball run on.
        order.Press = pressing > 12 && idle && match.Carrier < 0;
        if (Pressed(Button.Press)) alone = true;
        alone &= idle;
        if (Released(Button.Press) && alone && match.Carrier == self.Id) buffer.Queue(Act.Support);
        // LB held at any time during the flick makes it a turn, RT a long touch.
        if (right.Length() > .55f) (turning, knocking) = (lb || turning && looking != 0, Held(Button.Sprint) || knocking && looking != 0);
        combined |= turning && lb;
        if (!Flicked(right, out V way, out bool lasting) || match.Carrier != self.Id) return;
        float along = V.Dot(way, self.Face), across = MathGame.Cross2(self.Face, way);
        order.Look = way;
        order.Trick = turning ? Trick.Spin : knocking ? Trick.Knock
            : Math.Abs(across) > Math.Abs(along) ? lasting ? Trick.Roll : Trick.Feint : along > 0 ? Trick.Stepover : Trick.Drag;
    }

    // Wide in the last third the lob button crosses.
    private static bool Crossing(Match match, Player p) =>
        p.P.X * match.Direction(p.Team) > 22 && Math.Abs(p.P.Y) > 13;

    // The right stick acts when it returns to the middle, or once it has been held for a moment.
    private bool Flicked(V stick, out V way, out bool lasting)
    {
        way = look;
        lasting = false;
        if (stick.Length() > .55f)
        {
            look = MathGame.Unit(stick);
            if (looking < 0 || ++looking < Flick) return false;
            looking = -1;
            way = look;
            return lasting = true;
        }
        bool flick = looking > 0;
        looking = 0;
        return flick;
    }

    private Command Send(Command order, bool ready = true)
    {
        order.Action = buffer.Read(ready);
        if (order.Action == Act.None) return order;
        order.Power = order.Action == Act.Shoot ? .34f + .66f * released : released;
        if (order.Action is >= Act.Pass and <= Act.Shoot)
        {
            order.Style = style;
            order.GiveGo = go;
        }
        return order;
    }
}
