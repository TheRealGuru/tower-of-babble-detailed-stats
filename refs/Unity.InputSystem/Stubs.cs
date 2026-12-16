// Signatures only, so the plugin compiles without the game's files. Never shipped: the real game supplies these.
using UnityEngine.InputSystem.Controls;

namespace UnityEngine.InputSystem
{
    public abstract class InputControl { }
    public abstract class InputControl<TValue> : InputControl where TValue : struct { }
    public class InputDevice : InputControl { }

    public class Keyboard : InputDevice
    {
        public static Keyboard current { get { throw null; } }
        public ButtonControl ctrlKey { get { throw null; } }
    }
}

namespace UnityEngine.InputSystem.Controls
{
    public class AxisControl : InputControl<float> { }
    public class ButtonControl : AxisControl { public bool isPressed { get { throw null; } } }
}
