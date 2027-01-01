using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using ColossalFramework.UI;
using CS1Select;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
#endif
using UnityEngine;
using Input = CS1Select.Input;

namespace Bench
{
    /// <summary>Opens the game's own interface, with a small city below it, and gives the tests a mouse, a keyboard and a camera.</summary>
    public abstract class BenchTest : MonoBehaviour
    {
        protected const BindingFlags Hidden = BindingFlags.Static | BindingFlags.Instance | BindingFlags.NonPublic;
        private static readonly string Out = Path.GetFullPath("Out");
        protected Stage Stage;
        protected City City;
        private readonly List<string> _errors = new List<string>();
        private readonly Dictionary<string, int> _errorCount = new Dictionary<string, int>();
        private string _report = "", _expected;
        private int _passed, _failed, _times;

        /// <summary>Started by the editor. The rest happens in play mode, where the interface behaves as in the game.</summary>
        public static void Run()
        {
#if UNITY_EDITOR
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.runInBackground = true;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            GameObject o = new GameObject("BenchTest");
            switch (Setup[2])
            {
                case "select": o.AddComponent<SelectTest>(); break;
                case "move": o.AddComponent<MoveTest>(); break;
                case "copy": o.AddComponent<CopyTest>(); break;
                case "join": o.AddComponent<JoinTest>(); break;
                case "arrange": o.AddComponent<ArrangeTest>(); break;
                case "file": o.AddComponent<FileTest>(); break;
                case "objects": o.AddComponent<ObjectsTest>(); break;
                case "elsewhere": o.AddComponent<ElsewhereTest>(); break;
                default: throw new Exception("There is no test called " + Setup[2] + ".");
            }
            EditorApplication.isPlaying = true;
#endif
        }

        /// <summary>The size of the screen, the game's folder, the name of the test, and the mod this one replaces.</summary>
        protected static string[] Setup { get { return File.ReadAllLines("setup.txt"); } }

        protected abstract IEnumerator Play();

        private void Awake() { Application.logMessageReceived += OnLog; }

        private void Update() { if (Stage != null) Stage.Hold(); }

        private void OnLog(string message, string stack, LogType type)
        {
            if (type != LogType.Exception && type != LogType.Error && type != LogType.Assert && !message.StartsWith("Localization")) return;
            if (_expected != null && message.StartsWith(_expected)) { if (--_times == 0) _expected = null; return; }
            string key = message + "\n" + stack;
            int n;
            if (!_errorCount.TryGetValue(key, out n)) _errors.Add(key);
            _errorCount[key] = n + 1;
        }

        /// <summary>An error the test makes on purpose. It must come, and only once.</summary>
        protected void Expect(string message) { Expect(message, 1); }

        /// <summary>It must come exactly this many times.</summary>
        protected void Expect(string message, int times)
        {
            Check(_expected == null, "the test expected an error: " + _expected);
            _expected = message;
            _times = times;
        }

        protected bool Came { get { return _expected == null; } }

        private void Finish()
        {
            if (City != null) foreach (string e in City.Errors) OnLog("In the simulation: " + e, "", LogType.Exception);
            Check(_expected == null, "the test expected an error: " + _expected);
            foreach (MonoBehaviour m in FindObjectsOfType<MonoBehaviour>())
                for (Type t = m.GetType(); t != null; t = t.BaseType) if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(ColossalFramework.Singleton<>)) Note("The game started its " + m.GetType().Name + " by itself.");
            if (City != null) City.Close();
            foreach (string e in _errors) _report += "ERROR " + _errorCount[e] + " times: " + e + "\n";
            File.WriteAllText("test.txt", _report + _passed + " passed, " + _failed + " failed, " + _errors.Count + " errors\n");
#if UNITY_EDITOR
            EditorApplication.Exit(_failed == 0 && _errors.Count == 0 && _passed > 0 ? 0 : 1);
#endif
        }

        private void Start()
        {
            Directory.CreateDirectory(Out);
            StartCoroutine(Safely(Begin()));
        }

        /// <summary>Runs a test with everything it waits for. It always ends, and tells how far it got.</summary>
        private IEnumerator Safely(IEnumerator test)
        {
            const float longest = 75;
            Stack<IEnumerator> waiting = new Stack<IEnumerator>();
            waiting.Push(test);
            while (waiting.Count > 0)
            {
                IEnumerator now = waiting.Peek();
                bool more;
                try
                {
                    if (Time.realtimeSinceStartup > longest) throw new Exception("The test took too long.");
                    more = now.MoveNext();
                }
                catch (Exception e) { OnLog(e.ToString(), "", LogType.Exception); break; }
                if (!more) waiting.Pop();
                else if (now.Current is IEnumerator) waiting.Push((IEnumerator)now.Current);
                else yield return now.Current;
            }
            Finish();
        }

        private IEnumerator Begin()
        {
            string[] screen = Setup[0].Split('x');
            Stage = new Stage(Setup[1], LoadFont, delegate(Camera c) { Aim(c, int.Parse(screen[0]), int.Parse(screen[1])); return c; });
            foreach (string n in Stage.Notes) Note(n);
            BenchMouse.Wide = Stage.Camera.pixelWidth;
            BenchMouse.Tall = Stage.Camera.pixelHeight;
            BenchMouse.Visible = true;
            City = Stage.MakeCity(Shader.Find("Bench/Lines"));
            Stage.Open();
            yield return null;
            _loading.OnCreated(null);
            Stage.LevelLoaded();
            yield return Play();
        }

        protected void Note(string line) { _report += "  " + line + "\n"; }

        protected void Check(bool ok, string name) { if (ok) _passed++; else { _failed++; _report += "FAILED: " + name + "\n"; } }

        private static Font LoadFont(string name)
        {
#if UNITY_EDITOR
            return AssetDatabase.LoadAssetAtPath<Font>("Assets/Fonts/" + (name.Contains("Semibold") ? "OpenSansSemibold" : "OpenSans") + ".ttf");
#else
            return null;
#endif
        }

        // The mod

        private readonly CS1Select.Mod _mod = new CS1Select.Mod();
        private readonly Loading _loading = new Loading();
        protected Controller Mod { get { return Controller.Current; } }
        protected CS1Select.Settings Now { get { return Mod.Settings; } }

        protected IEnumerator StartMod()
        {
            System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
            _loading.OnLevelLoaded(ICities.LoadMode.LoadGame);
            Note("The mod started in " + clock.ElapsedMilliseconds + " ms.");
            Check(Mod != null && Colors.Problem == null, "the mod starts without a problem");
            return Frames(3);
        }

        protected IEnumerator StopMod() { _loading.OnLevelUnloading(); return Frames(3); }

        /// <summary>The game opens something else than a city, such as its editor for maps.</summary>
        protected IEnumerator Open(ICities.LoadMode mode) { _loading.OnLevelLoaded(mode); return Frames(3); }

        // Finding things

        protected static IEnumerable<T> All<T>(Component inside) where T : UIComponent
        {
            foreach (T c in inside.GetComponentsInChildren<T>()) if (c.isVisible) yield return c;
        }

        /// <summary>Where something is on the screen, in the interface's own units.</summary>
        protected Rect Place(UIComponent c)
        {
            // They go around: top left, top right, bottom right, bottom left.
            Vector3[] corners = c.GetCorners();
            float units = Stage.View.PixelsToUnits(), left = -Stage.View.GetScreenResolution().x / 2, top = Stage.View.GetScreenResolution().y / 2;
            Vector3 origin = Stage.View.transform.position;
            Vector2 a = (corners[0] - origin) / units, b = (corners[2] - origin) / units;
            return Rect.MinMaxRect(a.x - left, top - a.y, b.x - left, top - b.y);
        }

        protected static bool Near(Rect a, Rect b) { return Mathf.Abs(a.xMin - b.xMin) + Mathf.Abs(a.yMin - b.yMin) + Mathf.Abs(a.xMax - b.xMax) + Mathf.Abs(a.yMax - b.yMax) < 1f; }

        /// <summary>The game cuts off text that is too wide or too tall.</summary>
        protected static bool Fits(UITextComponent c, string text)
        {
            if (string.IsNullOrEmpty(text)) return true;
            UILabel l = c as UILabel;
            bool wrap = l != null && l.wordWrap;
            float wide = c.width - (l == null ? ((UIButton)c).textPadding.horizontal : 0);
            using (UIFontRenderer r = c.font.ObtainRenderer())
            {
                r.maxSize = new Vector2(wrap ? wide : 9999f, 9999f);
                r.wordWrap = wrap;
                r.multiLine = true;
                r.pixelRatio = 1f;
                r.textScale = c.textScale;
                Vector2 size = r.MeasureString(text);
                return size.x <= wide && size.y <= c.height + 1f;
            }
        }

        // The mouse and the keys. The game reads them once in each frame.

        protected IEnumerator Point(UIComponent c) { return Point(c, 0.5f, 0.5f); }

        protected IEnumerator Point(UIComponent c, float across, float down)
        {
            if (c == null) throw new Exception("The test did not find what it wanted to point at.");
            Vector3[] corners = c.GetCorners();
            Input.mousePosition = Stage.Camera.WorldToScreenPoint(corners[0] + (corners[1] - corners[0]) * across + (corners[3] - corners[0]) * down);
            return Frames(2);
        }

        /// <summary>Points at a place on the map.</summary>
        protected IEnumerator Point(Vector3 place) { Input.mousePosition = City.OnScreen(place); return Frames(3); }

        /// <summary>A click on the map where the mouse is.</summary>
        protected IEnumerator Click(int button) { City.Click(button); return Frames(3); }

        protected IEnumerator Click(Vector3 place) { yield return Point(place); yield return Click(0); }

        protected IEnumerator PointAway() { Input.mousePosition = new Vector3(Stage.Camera.pixelWidth * 0.5f, Stage.Camera.pixelHeight * 0.9f); return Frames(2); }

        protected IEnumerator Press(bool down) { Input.Down = down; return Frames(2); }

        protected IEnumerator Click(UIComponent c) { return Click(c, 0.5f, 0.5f); }

        protected IEnumerator Click(UIComponent c, float across, float down)
        {
            yield return Point(c, across, down);
            yield return Press(true);
            yield return Press(false);
        }

        protected IEnumerator Wheel(float turns) { Input.Wheel = turns; yield return null; Input.Wheel = 0; yield return Frames(2); }

        /// <summary>For the mod's own shortcuts.</summary>
        protected IEnumerator Shortcut(params KeyCode[] keys)
        {
            Input.Keys = keys;
            Input.PressedAt = Time.frameCount + 1;
            yield return Frames(2);
            Input.Keys = new KeyCode[0];
            yield return null;
        }

        /// <summary>For the part of the interface that has the focus.</summary>
        protected IEnumerator Key(KeyCode key)
        {
            typeof(UIInput).GetMethod("ProcessKeyEvent", Hidden).Invoke(Stage.View.GetComponent<UIInput>(), new object[] { UnityEngine.EventType.KeyDown, key, EventModifiers.None });
            return Frames(2);
        }

        protected IEnumerator Frames(int n) { for (int i = 0; i < n; i++) yield return null; }

        protected IEnumerator Wait(float seconds) { for (float until = Time.realtimeSinceStartup + seconds; Time.realtimeSinceStartup < until;) yield return null; }

        // Pictures

        protected static void Aim(Camera camera, int wide, int tall)
        {
            // The editor complains when a camera in use gets another target.
            camera.enabled = false;
            camera.targetTexture = new RenderTexture(wide, tall, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            camera.enabled = true;
        }

        protected IEnumerator Shoot(string name)
        {
            yield return Frames(3);
            Camera camera = Stage.Camera;
            RenderTexture was = RenderTexture.active;
            RenderTexture.active = camera.targetTexture;
            camera.clearFlags = CameraClearFlags.Depth;
            City.Draw();
            camera.Render();
            RenderTexture.active = camera.targetTexture;
            Texture2D t = new Texture2D(camera.pixelWidth, camera.pixelHeight, TextureFormat.RGB24, false);
            t.ReadPixels(new Rect(0, 0, t.width, t.height), 0, 0);
            RenderTexture.active = was;
            File.WriteAllBytes(Path.Combine(Out, name + ".png"), t.EncodeToPNG());
            Destroy(t);
        }
    }
}
