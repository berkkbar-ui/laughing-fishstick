using Godot;
using FootballSim;
using V = System.Numerics.Vector2;

internal sealed class Controls(bool away)
{
    private ActionBuffer buffer;
    private int charge;
    private bool charging;
    public bool Sliding => buffer.Pending == Act.Tackle;
    public float Power => charge / 54f;
    public V Aim { get; private set; }
    public float Windup => charging ? .35f + .6f*Power :
        buffer.Pending is Act.Pass or Act.Loft or Act.Through or Act.Cross or Act.Shoot ?
            .55f * System.Math.Min(1,(ActionBuffer.Lifetime-buffer.Remaining)/6f) : 0;
    private readonly Key[] bindings = away
        ? [Key.Kp1, Key.Kp3, Key.Kp4, Key.Kp2, Key.Kp5, Key.Kp6]
        : [Key.J, Key.L, Key.U, Key.K, Key.I, Key.O];
    private static readonly JoyButton[] Buttons =
        [JoyButton.A, JoyButton.Y, JoyButton.X, JoyButton.B, JoyButton.RightShoulder, JoyButton.LeftShoulder];
    private static readonly Act[] Actions = [Act.Pass, Act.Through, Act.Loft, Act.Shoot, Act.Tackle, Act.Switch];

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
            InputEventKey key => System.Array.IndexOf(bindings, key.Keycode),
            InputEventJoypadButton button when button.Device == Pad(local) => System.Array.IndexOf(Buttons, button.ButtonIndex),
            _ => -1
        };
        if (i < 0) return;
        if (!e.IsPressed())
        {
            if (charging && Actions[i] == Act.Shoot) ReleaseShot();
            return;
        }
        Clear();
        if (Actions[i] == Act.Shoot) charging = true;
        else buffer.Queue(Actions[i]);
    }

    private void ReleaseShot()
    {
        charging = false;
        buffer.Queue(Act.Shoot);
    }

    public void Clear()
    {
        charge = 0;
        charging = false;
        buffer.Clear();
    }

    public void Contact(Touch touch)
    {
        if (touch is Touch.Laces or Touch.Instep or Touch.Header or Touch.Tackle) Clear();
    }

    public Command Read(bool local, int proDirection, Match match)
    {
        if (!charging && buffer.Remaining == 0) charge = 0;
        if (charging && ++charge >= 54) ReleaseShot();
        int pad = Pad(local);
        float KeyAxis(Key home, Key second) => Input.IsKeyPressed(away ? second : home) ? 1 : 0;
        float Axis(JoyAxis axis) => pad < 0 ? 0 : Input.GetJoyAxis(pad, axis);
        var stick = new V(Axis(JoyAxis.LeftX), -Axis(JoyAxis.LeftY));
        if (stick.Length() < .18f) stick = default;
        var move = MathGame.Limit(stick + new V(
            KeyAxis(Key.D, Key.Right) - KeyAxis(Key.A, Key.Left),
            KeyAxis(Key.W, Key.Up) - KeyAxis(Key.S, Key.Down)), 1);
        if (proDirection != 0) move = new V(move.Y, -move.X) * proDirection;
        bool sprint = KeyAxis(Key.Shift, Key.Kp0) > 0 || Axis(JoyAxis.TriggerRight) > .4f;
        Aim = move;
        if (sprint && buffer.Pending == Act.Loft && buffer.Remaining == ActionBuffer.Lifetime)
            buffer.Queue(Act.Cross);
        bool prepare = match.Carrier == match.Selected[away ? 1 : 0] &&
            buffer.Pending is Act.Pass or Act.Through or Act.Loft or Act.Cross;
        bool live = match.State is Phase.Play or Phase.Shootout ||
            (match.State is Phase.KickOff or Phase.Corner or Phase.GoalKick or Phase.FreeKick or Phase.Throw
                && buffer.Pending != Act.Switch);
        var action = buffer.Read(live && (!prepare || buffer.Remaining <= ActionBuffer.Lifetime-6));
        return new Command
        {
            Move = move, Sprint = sprint,
            Jockey = KeyAxis(Key.Ctrl, Key.KpPeriod) > 0 || Axis(JoyAxis.TriggerLeft) > .4f,
            Action = action, Power = .34f + .66f*Power
        };
    }
}
