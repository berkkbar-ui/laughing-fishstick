using Godot;
using FootballSim;
using System;
using V = System.Numerics.Vector2;

// The buttons of one player, laid out like a gamepad. The rows of the settings menu follow this order.
internal enum Button { Pass, Shoot, Cross, Through, Switch, Press, Sprint, Shield, Up, Left, Down, Right, LookUp, LookLeft, LookDown, LookRight }

// Turns the buttons of one player into a Command per tick, with the control scheme of the FC and FIFA series:
//   attack   A pass, X lob or cross, Y through ball, B shot. Held longest goes furthest.
//            RB + A driven pass, RB + Y threaded through ball, RB + B finesse shot
//            LB + A pass and go, LB + Y lofted through ball, LB + B chip, LB + RB + B power shot
//            B then B low shot, B then A fake shot, LB alone sends a team-mate on a run, LT shields the ball
//   skills   right stick flicked sideways a feint, held sideways a ball roll, up a stepover, down a drag back, LB + any a spin
//   defence  A contain, B tackle, X slide tackle, Y call the keeper out, LB change player, RB second man presses,
//            LT jockey, right stick change player in that direction
// RT sprints. A kick pressed before the ball arrives is played first time.
internal sealed class Controls(bool away)
{
    public const int FullCharge = 54;
    private const int Count = 16, Flick = 22;
    private static readonly JoyButton[] PadButtons = [JoyButton.A, JoyButton.B, JoyButton.X, JoyButton.Y, JoyButton.LeftShoulder, JoyButton.RightShoulder];
    // The home side plays on the letters, the away side on the number pad.
    public readonly Key[] Bindings = away
        ? [Key.Kp2, Key.Kp6, Key.Kp4, Key.Kp8, Key.Kp7, Key.Kp9, Key.Kp0, Key.KpPeriod, Key.Up, Key.Left, Key.Down, Key.Right, Key.Home, Key.Delete, Key.End, Key.Pagedown]
        : [Key.K, Key.L, Key.J, Key.I, Key.U, Key.O, Key.Shift, Key.Space, Key.W, Key.A, Key.S, Key.D, Key.T, Key.F, Key.G, Key.H];
    private readonly bool[] held = new bool[Count], before = new bool[Count];
    private ActionBuffer buffer;
    private int charge, looking;
    private Act charging = Act.None;
    private Style style;
    private float released;
    private bool go, combined, turning;
    private V look;
    public Assist Assist = Assist.Assisted;
    public float Power => charge / (float)FullCharge;
    public V Aim { get; private set; }

    private int Pad(bool shared)
    {
        var ids = Input.GetConnectedJoypads();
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
        charge = looking = 0;
        charging = Act.None;
        buffer.Clear();
        look = default;
        // A button still down from a menu does not count as pressed.
        Array.Fill(before, true);
        Array.Fill(held, true);
    }

    // The ball has been played: whatever was still pending for it is dropped.
    public void Played(Touch touch)
    {
        if (touch is not (Touch.Laces or Touch.Instep or Touch.Header or Touch.Tackle)) return;
        charge = 0;
        charging = Act.None;
        buffer.Clear();
    }

    // shared: two people play on this machine. steer turns the stick when the camera stands behind a set piece.
    public Command Read(bool shared, Match match, Func<V, V>? steer = null)
    {
        int pad = Pad(shared), team = away ? 1 : 0;
        held.CopyTo(before, 0);
        for (int i = 0; i < Count; i++)
            held[i] = Input.IsKeyPressed(Bindings[i]) || i < PadButtons.Length && pad >= 0 && Input.IsJoyButtonPressed(pad, PadButtons[i]);
        held[(int)Button.Sprint] |= Axis(pad, JoyAxis.TriggerRight) > .4f;
        held[(int)Button.Shield] |= Axis(pad, JoyAxis.TriggerLeft) > .4f;
        float Key(Button b) => Held(b) ? 1 : 0;
        V move = MathGame.Limit(Stick(pad, JoyAxis.LeftX, JoyAxis.LeftY) + new V(Key(Button.Right) - Key(Button.Left), Key(Button.Up) - Key(Button.Down)), 1);
        V right = MathGame.Limit(Stick(pad, JoyAxis.RightX, JoyAxis.RightY)
            + new V(Key(Button.LookRight) - Key(Button.LookLeft), Key(Button.LookUp) - Key(Button.LookDown)), 1);
        if (steer != null) (move, right) = (steer(move), steer(right));
        Aim = move;
        var order = new Command { Move = move, Sprint = Held(Button.Sprint), Jockey = Held(Button.Shield), Assist = Assist };
        if (match.State is not (Phase.Play or Phase.Penalty or Phase.Shootout))
        {
            // The same button that confirms in the menus cuts a stoppage short.
            order.Skip = Pressed(Button.Pass);
            return order;
        }
        var self = match.Players[match.Selected[team]];
        bool defending = match.State == Phase.Play && match.Carrier >= 0 && match.Players[match.Carrier].Team != team;
        if (Pressed(Button.Switch)) combined = false;
        if (defending) Defend(ref order, right, match, team);
        else Attack(ref order, right, match, self);
        if (Released(Button.Switch) && !combined && !defending) buffer.Queue(Act.Switch);
        return Send(order, match);
    }

    private void Defend(ref Command order, V right, Match match, int team)
    {
        charging = Act.None;
        charge = 0;
        order.Contain = Held(Button.Pass);
        order.Press = Held(Button.Press);
        order.Rush = Held(Button.Through);
        if (Pressed(Button.Shoot)) buffer.Queue(Act.Tackle);
        if (Pressed(Button.Cross)) buffer.Queue(Act.Slide);
        if (Pressed(Button.Switch)) buffer.Queue(Act.Switch);
        if (Flicked(right, out V way, out _))
        {
            order.Look = way;
            buffer.Queue(Act.Switch);
        }
    }

    private void Attack(ref Command order, V right, Match match, Player self)
    {
        bool lb = Held(Button.Switch), rb = Held(Button.Press);
        for (var b = Button.Pass; b <= Button.Through; b++)
        {
            if (!Pressed(b)) continue;
            if (lb) combined = true;
            bool swinging = self.Kicking(match.Tick) && self.KickKind == Kick.Shot || charging == Act.Shoot;
            if (b == Button.Pass && swinging)
            {
                // Pass during a shot: the shot was a bluff.
                charging = Act.None;
                charge = 0;
                buffer.Clear();
                order.Trick = Trick.FakeShot;
                order.Look = order.Move;
                return;
            }
            if (b == Button.Shoot && (swinging || buffer.Pending == Act.Shoot))
            {
                style = Style.Low;
                order.Style = Style.Low;
                continue;
            }
            buffer.Clear();
            charge = 0;
            charging = b switch { Button.Shoot => Act.Shoot, Button.Through => Act.Through, Button.Cross => Crossing(match, self) ? Act.Cross : Act.Loft, _ => Act.Pass };
            style = Style.Normal;
            go = false;
        }
        if (charging != Act.None)
        {
            // The shoulder buttons count at any time while the kick is charged.
            if (lb) combined = true;
            if (style != Style.Low && (lb || rb))
                style = charging switch
                {
                    Act.Shoot => lb && rb ? Style.Power : lb ? Style.Chip : Style.Finesse,
                    Act.Through => lb ? Style.Chip : Style.Driven,
                    _ => rb ? Style.Driven : style
                };
            go |= charging == Act.Pass && lb;
            var button = charging switch { Act.Shoot => Button.Shoot, Act.Through => Button.Through, Act.Pass => Button.Pass, _ => Button.Cross };
            if (++charge >= FullCharge || !Held(button))
            {
                released = Power;
                buffer.Queue(charging);
                charging = Act.None;
            }
        }
        else if (buffer.Remaining == 0) charge = 0;
        // LB held at any time during the flick makes it a turn.
        if (right.Length() > .55f) turning = lb || turning && looking != 0;
        combined |= turning && lb;
        if (!Flicked(right, out V way, out bool lasting) || match.Carrier != self.Id) return;
        float along = V.Dot(way, self.Face), across = MathGame.Cross2(self.Face, way);
        order.Look = way;
        order.Trick = turning ? Trick.Spin : Math.Abs(across) > Math.Abs(along) ? lasting ? Trick.Roll : Trick.Feint : along > 0 ? Trick.Stepover : Trick.Drag;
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

    private Command Send(Command order, Match match)
    {
        order.Action = buffer.Read(match.State != Phase.Play || !match.Placed || buffer.Pending != Act.Switch);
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
