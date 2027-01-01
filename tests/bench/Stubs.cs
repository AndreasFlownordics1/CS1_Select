using ColossalFramework.UI;
using UnityEngine;

namespace CS1Select
{
    /// <summary>A mouse and keys the test moves and presses. It hides Unity's class of the same name from the mod.</summary>
    public static class Input
    {
        public static Vector3 mousePosition { get { return BenchMouse.Position; } set { BenchMouse.Position = value; } }
        public static bool Down, RightDown;
        public static float Wheel;
        /// <summary>The keys that are held. The last one went down in this frame.</summary>
        public static KeyCode[] Keys = new KeyCode[0];
        public static int PressedAt = -1;

        public static bool GetMouseButton(int button) { return button == 0 ? Down : button == 1 && RightDown; }
        /// <summary>The picture before which the button went both down and up.</summary>
        public static int ClickedAt = -1;
        public static bool GetMouseButtonDown(int button) { return button == 0 && ClickedAt == Time.frameCount; }
        public static bool GetKey(KeyCode key) { for (int i = 0; i < Keys.Length; i++) if (Keys[i] == key) return true; return false; }
        public static bool GetKeyDown(KeyCode key) { return Keys.Length > 0 && Keys[Keys.Length - 1] == key && PressedAt == Time.frameCount; }
    }

    /// <summary>Unity hides a click from everybody while there is no window, and calls it ignored. The mod compares with this instead.</summary>
    public static class EventType { public const UnityEngine.EventType MouseDown = UnityEngine.EventType.Ignore, MouseUp = UnityEngine.EventType.MouseUp; }
}

namespace Bench
{
    /// <summary>Hands the same mouse to the game's own interface code.</summary>
    public class TestMouse : MonoBehaviour, IInputTranslator
    {
        private bool _was, _is;
        private void Update() { _was = _is; _is = CS1Select.Input.Down; }
        public bool GetKeyDown(KeyCode key) { return false; }
        public bool GetKeyUp(KeyCode key) { return false; }
        public float GetAxis(string axis) { return axis == "Mouse ScrollWheel" ? CS1Select.Input.Wheel : 0f; }
        public Vector2 GetMousePosition() { return CS1Select.Input.mousePosition; }
        public bool GetMouseButton(int button) { return button == 0 && _is; }
        public bool GetMouseButtonDown(int button) { return button == 0 && _is && !_was; }
        public bool GetMouseButtonUp(int button) { return button == 0 && !_is && _was; }
    }
}
