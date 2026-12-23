using Godot;
using FootballSim;
using V = System.Numerics.Vector2;

// Player input. Every kick button charges while held: the hold sets pass distance and pace, loft height and shot power,
// and the kick is requested on release (or at full charge). A tap is a short, firm pass sent the moment the button is
// let go, so there is no added latency beyond the hold itself. Pressed before the ball arrives, a kick is played first
// time by the simulation. Holding the jockey modifier while passing makes it a give-and-go; sprint with a loft makes it
// a cross; switch while in possession calls a team-mate's run.
internal sealed class Controls(bool away)
{
    public const int FullCharge = 54;
    private ActionBuffer buffer;
    private int charge;
    private Act charging = Act.None;
    private float released;
    public Assist Assist = Assist.Assisted;
    public float Power => charge / (float)FullCharge;
    public V Aim { get; private set; }
    public bool Charging => charging != Act.None;
    public Act ChargingAction => charging;
    public float Windup => Charging ? .35f + .6f * Power :
        buffer.Pending is Act.Pass or Act.Loft or Act.Through or Act.Cross or Act.Shoot ?
            .55f * System.Math.Min(1, (ActionBuffer.Lifetime - buffer.Remaining) / 6f) : 0;
    // The six actions in the order of Actions, then the held keys at the indices below.
    public const int Up = 6, Left = 7, Down = 8, Right = 9, Sprint = 10, Jockey = 11;
    public readonly Key[] Bindings = away
        ? [Key.Kp1, Key.Kp3, Key.Kp4, Key.Kp2, Key.Kp5, Key.Kp6, Key.Up, Key.Left, Key.Down, Key.Right, Key.Kp0, Key.KpPeriod]
        : [Key.J, Key.L, Key.U, Key.K, Key.I, Key.O, Key.W, Key.A, Key.S, Key.D, Key.Shift, Key.Ctrl];
    private static readonly JoyButton[] Buttons =
        [JoyButton.A, JoyButton.Y, JoyButton.X, JoyButton.B, JoyButton.RightShoulder, JoyButton.LeftShoulder];
    private static readonly Act[] Actions = [Act.Pass, Act.Through, Act.Loft, Act.Shoot, Act.Tackle, Act.Switch];

    private static bool Kick(Act a) => a is Act.Pass or Act.Through or Act.Loft or Act.Shoot;

    private int Pad(bool local)
    {
        var ids = Input.GetConnectedJoypads();
        if (ids.Count == 0 || (local && !away && ids.Count == 1)) return -1;
        return ids[away && ids.Count > 1 ? 1 : 0];
    }

    public void Press(InputEvent e, bool local)
    {
        if (e.IsEcho()) return;
        int i = e switch
        {
            InputEventKey key => System.Array.IndexOf(Bindings, key.Keycode),
            InputEventJoypadButton button when button.Device == Pad(local) => System.Array.IndexOf(Buttons, button.ButtonIndex),
            _ => -1
        };
        if (i < 0 || i >= Actions.Length) return;
        var act = Actions[i];
        if (!e.IsPressed())
        {
            if (charging == act) Release();
            return;
        }
        Clear();
        if (Kick(act)) charging = act;
        else buffer.Queue(act);
    }

    private void Release()
    {
        released = Power;
        buffer.Queue(charging);
        charging = Act.None;
    }

    public void Clear()
    {
        charge = 0;
        charging = Act.None;
        buffer.Clear();
    }

    public void Contact(Touch touch)
    {
        if (touch is Touch.Laces or Touch.Instep or Touch.Header or Touch.Tackle) Clear();
    }

    public Command Read(bool local, Match match)
    {
        if (Charging && ++charge >= FullCharge) Release();
        if (!Charging && buffer.Remaining == 0) charge = 0;
        int pad = Pad(local);
        float Held(int binding) => Input.IsKeyPressed(Bindings[binding]) ? 1 : 0;
        float Axis(JoyAxis axis) => pad < 0 ? 0 : Input.GetJoyAxis(pad, axis);
        var stick = new V(Axis(JoyAxis.LeftX), -Axis(JoyAxis.LeftY));
        if (stick.Length() < .18f) stick = default;
        var move = MathGame.Limit(stick + new V(
            Held(Right) - Held(Left),
            Held(Up) - Held(Down)), 1);
        bool sprint = Held(Sprint) > 0 || Axis(JoyAxis.TriggerRight) > .4f;
        bool modifier = Held(Jockey) > 0 || Axis(JoyAxis.TriggerLeft) > .4f;
        Aim = move;
        if (sprint && buffer.Pending == Act.Loft && buffer.Remaining == ActionBuffer.Lifetime)
            buffer.Queue(Act.Cross);
        bool live = match.State is Phase.Play or Phase.Shootout or Phase.Penalty ||
            (match.State is Phase.KickOff or Phase.Corner or Phase.GoalKick or Phase.FreeKick or Phase.Throw
                && buffer.Pending != Act.Switch);
        var action = buffer.Read(live);
        float power = action == Act.Shoot ? .34f + .66f * released : released;
        return new Command
        {
            Move = move,
            Sprint = sprint,
            // On the ball the modifier shields; held as a pass is released it makes the pass a give-and-go.
            Jockey = modifier,
            Action = action,
            Power = power,
            Assist = Assist,
        };
    }
}
