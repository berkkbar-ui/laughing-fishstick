using Godot;
using FootballSim;
using V = System.Numerics.Vector2;

internal sealed class Controls(bool away)
{
    private Act queued;
    private int grace;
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
        if (!e.IsPressed() || e.IsEcho()) return;
        int i = e switch
        {
            InputEventKey key => System.Array.IndexOf(bindings, key.Keycode),
            InputEventJoypadButton button when button.Device == Pad(local) => System.Array.IndexOf(Buttons, button.ButtonIndex),
            _ => -1
        };
        if (i < 0) return;
        queued = Actions[i];
        grace = queued == Act.Switch ? 1 : 26;
    }

    public void Clear() => grace = 0;

    public Command Read(bool local, int proDirection)
    {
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
        var action = grace > 0 ? queued : Act.None;
        if (grace > 0) grace--;
        return new Command
        {
            Move = move, Sprint = sprint,
            Jockey = KeyAxis(Key.Ctrl, Key.KpPeriod) > 0 || Axis(JoyAxis.TriggerLeft) > .4f,
            Action = sprint && action == Act.Loft ? Act.Cross : action
        };
    }
}
