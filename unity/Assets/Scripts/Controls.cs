#if FOOTBALL_READY
using UnityEngine.InputSystem;
using V = System.Numerics.Vector2;

namespace FootballSim.Unity
{
    public sealed class Controls
    {
        readonly bool second;
        Command held;
        int remaining;
        public Controls(bool away) => second = away;
        public void Sample(bool two)
        {
            var k = Keyboard.current;
            int index = second ? (Gamepad.all.Count > 1 ? 1 : 0) : 0;
            var pad = Gamepad.all.Count > index && (!two || second || Gamepad.all.Count > 1) ? Gamepad.all[index] : null;
            bool Down(Key a, Key b) => k != null && k[second ? b : a].isPressed;
            bool Tap(Key a, Key b) => k != null && k[second ? b : a].wasPressedThisFrame;
            var stick = pad?.leftStick.ReadValue() ?? default;
            held.Move = MathGame.Limit(new V(stick.x + (Down(Key.D, Key.RightArrow) ? 1 : 0) - (Down(Key.A, Key.LeftArrow) ? 1 : 0), stick.y + (Down(Key.W, Key.UpArrow) ? 1 : 0) - (Down(Key.S, Key.DownArrow) ? 1 : 0)), 1);
            held.Sprint = Down(Key.LeftShift, Key.RightShift) || pad?.rightTrigger.isPressed == true;
            held.Jockey = Down(Key.LeftCtrl, Key.RightCtrl) || pad?.leftTrigger.isPressed == true;
            Act action = Tap(Key.J, Key.Numpad1) || pad?.buttonSouth.wasPressedThisFrame == true ? Act.Pass :
                Tap(Key.K, Key.Numpad2) || pad?.buttonEast.wasPressedThisFrame == true ? Act.Shoot :
                Tap(Key.L, Key.Numpad3) || pad?.buttonNorth.wasPressedThisFrame == true ? Act.Through :
                Tap(Key.U, Key.Numpad4) || pad?.buttonWest.wasPressedThisFrame == true ? (held.Sprint ? Act.Cross : Act.Loft) :
                Tap(Key.I, Key.Numpad5) || pad?.rightShoulder.wasPressedThisFrame == true ? Act.Tackle :
                Tap(Key.O, Key.Numpad6) || pad?.leftShoulder.wasPressedThisFrame == true ? Act.Switch : Act.None;
            if (action != Act.None)
            {
                held.Action = action;
                remaining = action == Act.Switch ? 1 : 26;
            }
        }

        public Command Read()
        {
            if (remaining-- <= 0)
                held.Action = Act.None;
            return held;
        }

        public void Consume() => remaining = 0;
    }
}
#endif
