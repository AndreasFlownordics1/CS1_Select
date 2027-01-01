using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using ColossalFramework.Math;
using ColossalFramework.UI;
using CS1Select;
using ICities;
using MoveIt;
using UnityEngine;
using Input = CS1Select.Input;
using Object = UnityEngine.Object;

namespace Bench
{
    /// <summary>Uses the mod as a player would: paints, picks, takes back, and does the same together with the real Move It.</summary>
    public class SelectTest : BenchTest
    {
        /// <summary>The city's own file.</summary>
        internal class CityFile : ISerializableData
        {
            public readonly Dictionary<string, byte[]> All = new Dictionary<string, byte[]>();
            public IManagers managers { get { return null; } }
            public string[] EnumerateData() { return new List<string>(All.Keys).ToArray(); }
            public byte[] LoadData(string id) { byte[] d; return All.TryGetValue(id, out d) ? d : null; }
            public void SaveData(string id, byte[] data) { All[id] = data; }
            public void EraseData(string id) { All.Remove(id); }
            public bool SaveGame(string name) { return false; }
            public bool LoadGame(string name) { return false; }
        }

        /// <summary>Draws the props with the game's own code, and remembers the color each of them got.</summary>
        private class PropDrawer : MonoBehaviour
        {
            public City City;
            public readonly Dictionary<ushort, int> Drawn = new Dictionary<ushort, int>();
            private void Update()
            {
                RenderManager.CameraInfo view = (RenderManager.CameraInfo)typeof(City).GetField("_view", Hidden).GetValue(City);
                if (view.m_camera == null) return;
                PropManager props = PropManager.instance;
                view.m_layerMask = -1;
                Drawn.Clear();
                for (int i = 1; i < props.m_props.m_buffer.Length; i++)
                {
                    if (props.m_props.m_buffer[i].m_flags == 0) continue;
                    props.m_materialBlock.Clear();
                    props.m_props.m_buffer[i].RenderInstance(view, (ushort)i, -1);
                    Vector4 c = props.m_materialBlock.GetVector(props.ID_Color);
                    Color shown = new Color(c.x, c.y, c.z, c.w);
                    Drawn[(ushort)i] = Colors.From(QualitySettings.activeColorSpace == ColorSpace.Linear && Linear ? shown.gamma : shown);
                }
            }
            private static bool Linear;
            private void Awake()
            {
                // Unity keeps colors in another form in some projects.
                MaterialPropertyBlock b = new MaterialPropertyBlock();
                int id = Shader.PropertyToID("_Color");
                b.SetColor(id, Color.gray);
                Linear = b.GetVector(id).x < 0.4f;
            }
        }

        private static readonly int[] Four = { 0x808080, 0x3060A0, 0xA0A030, 0x309050 };
        private readonly CityFile _file = new CityFile();
        private readonly CityData _data = new CityData();
        private PropDrawer _drawer;
        private PropInfo _bench, _lamp;
        private readonly List<ushort> _props = new List<ushort>();

        protected override IEnumerator Play()
        {
            _bench = Make("123.Bench_Data");
            _lamp = Make("456.Lamp_Data");
            NetInfo street = Stage.Nets.Find(delegate(NetInfo n) { return n.name == "Basic Road"; }), high = Stage.Nets.Find(delegate(NetInfo n) { return n.name == "Basic Road Elevated"; });
            City.Road(street, City.Land(-240f, 0f), City.Land(-160f, 0f), City.Land(-80f, 0f), City.Land(0f, 0f), City.Land(80f, 0f));
            City.Road(high, City.Land(-240f, 80f), City.Land(-160f, 80f), City.Land(-80f, 80f));
            City.House(Stage.Buildings.Find(delegate(BuildingInfo b) { return b.name == "L1 2x2 Detached01"; }), City.Land(-40f, 60f), 0f);
            City.Finish();
            for (int i = 0; i < 8; i++) _props.Add(Prop(i < 6 ? _bench : _lamp, City.Land(-60f + 24f * i, -50f)));

            // What Prop Painter has saved: one painted prop, and one with the color it has anyway.
            byte[] old = new byte[123 + 262144];
            old[120] = 1;
            Store before = new Store(65536);
            before[_props[7]] = 0x112233;
            before[_props[6]] = Colors.Own(_lamp, _props[6]);
            uint free = 60000;
            while (_props.Contains((ushort)free)) free++;
            before[free] = 0x445566;
            _file.All["PropPainter"] = SavedColors.WriteOld(old, before);
            _data.OnCreated(_file);
            _data.OnLoadData();
            yield return StartMod();
            Check(Colors.Store.Count == 1 && Colors.Store[_props[7]] == 0x112233, "the painted prop is read from Prop Painter, and only that: " + Colors.Store.Count);
            _drawer = new GameObject("Props").AddComponent<PropDrawer>();
            _drawer.City = City;
            City.Look(new Vector3(20f, City.Ground, 0f), 260f, 50f, 0f);
            yield return Shoot("0 closed");
            yield return Frames(3);
            Check(_drawer.Drawn.Count == 8, "the game draws the props: " + _drawer.Drawn.Count);
            int a = _drawer.Drawn[_props[0]];
            Check(Same(a, Own(0)) && Shows(7, 0x112233), "the game draws props in their own color (" + Shade.Write(a) + ") and in the painted one (" + Shade.Write(_drawer.Drawn[_props[7]]) + ")");

            yield return Window_();
            yield return Painting();
            yield return Picking();
            yield return WithMoveIt();
            yield return Saving();
            yield return Ending();
        }

        private int Own(int i) { return Colors.Own(PropManager.instance.m_props.m_buffer[_props[i]].Info, _props[i]); }
        /// <summary>Unity rounds a color on its way, by one step at most.</summary>
        private bool Shows(int i, int color) { return Same(_drawer.Drawn[_props[i]], color); }
        private static bool Same(int a, int b) { for (int s = 0; s < 24; s += 8) if (Math.Abs((a >> s & 255) - (b >> s & 255)) > 1) return false; return true; }

        internal static PropInfo Make(string name)
        {
            GameObject o = new GameObject(name);
            o.SetActive(false);
            PropInfo p = o.AddComponent<PropInfo>();
            GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Mesh m = Object.Instantiate(cube.GetComponent<MeshFilter>().sharedMesh);
            Object.Destroy(cube);
            Vector3[] v = m.vertices;
            for (int i = 0; i < v.Length; i++) v[i] = (v[i] + Vector3.up * 0.5f) * 9f;
            m.vertices = v;
            m.RecalculateBounds();
            p.m_mesh = m;
            p.m_material = new Material(Shader.Find("Unlit/Color"));
            p.m_generatedInfo = ScriptableObject.CreateInstance<PropInfoGen>();
            p.m_generatedInfo.m_size = Vector3.one * 9f;
            p.m_generatedInfo.m_center = Vector3.up * 4.5f;
            p.m_generatedInfo.m_propInfo = p;
            p.m_color0 = Colors.To(Four[0]); p.m_color1 = Colors.To(Four[1]); p.m_color2 = Colors.To(Four[2]); p.m_color3 = Colors.To(Four[3]);
            p.m_minScale = p.m_maxScale = 1f;
            p.m_maxRenderDistance = p.m_lodRenderDistance = 9000f;
            p.m_effects = new PropInfo.Effect[0];
            p.m_effectLayer = -1;
            p.m_prefabDataLayer = 0;
            p.m_hasRenderer = true;
            p.m_illuminationOffRange = new Vector2(1000f, 1000f);
            p.m_class = ScriptableObject.CreateInstance<ItemClass>();
            p.m_class.m_layer = ItemClass.Layer.Default;
            p.m_isCustomContent = true;
            p.m_prefabInitialized = true;
            PrefabCollection<PropInfo>.PrefabData d = new PrefabCollection<PropInfo>.PrefabData { m_name = name, m_refcount = 1, m_prefab = p };
            foreach (string list in new string[] { "m_scenePrefabs", "m_simulationPrefabs" })
            {
                FastList<PrefabCollection<PropInfo>.PrefabData> all = (FastList<PrefabCollection<PropInfo>.PrefabData>)typeof(PrefabCollection<PropInfo>).GetField(list, Hidden).GetValue(null);
                p.m_prefabDataIndex = all.m_size;
                all.Add(d);
            }
            ((Dictionary<string, PrefabCollection<PropInfo>.PrefabData>)typeof(PrefabCollection<PropInfo>).GetField("m_prefabDict", Hidden).GetValue(null))[name] = d;
            return p;
        }

        internal static ushort Prop(PropInfo kind, Vector3 at)
        {
            ushort id;
            if (!PropManager.instance.CreateProp(out id, ref SimulationManager.instance.m_randomizer, kind, at, 0f, true)) throw new Exception("No prop was made.");
            return id;
        }

        private Vector3 Top(int i) { return PropManager.instance.m_props.m_buffer[_props[i]].Position + Vector3.up * 5f; }

        // The window

        private UIPanel Root { get { return UIView.Find<UIPanel>(Window.RootName); } }
        private bool IsOpen { get { return Root != null && Root.isVisible; } }
        private UIButton Button(string text) { foreach (UIButton b in All<UIButton>(Root)) if (b.text == text) return b; throw new Exception("There is no button called " + text); }
        private UIPanel Bar(int which)
        {
            List<UIPanel> bars = new List<UIPanel>();
            foreach (UIPanel p in All<UIPanel>(Root)) if (p != Root && p.GetComponentInChildren<UITextureSprite>() != null) bars.Add(p);
            bars.Sort(delegate(UIPanel x, UIPanel y) { return Place(x).yMin.CompareTo(Place(y).yMin); });
            return bars[which];
        }

        /// <summary>One of the last colors. They change places when one is used.</summary>
        private UIButton Swatch(int color)
        {
            foreach (UIButton b in All<UIButton>(Root)) if (b.isVisible && b.text == "" && Same(Colors.From(b.color), color)) return b;
            throw new Exception("The color " + Shade.Write(color) + " is not among the last ones.");
        }

        private IEnumerator Slide(int which, float to)
        {
            yield return Point(Bar(which), 0.5f, 0.5f);
            yield return Press(true);
            yield return Point(Bar(which), to, 0.5f);
            yield return Press(false);
        }

        private IEnumerator Window_()
        {
            yield return Shortcut(KeyCode.LeftControl, KeyCode.LeftShift, KeyCode.S);
            Check(IsOpen, "the shortcut opens the window");
            string cut = "";
            Rect all = Place(Root);
            foreach (string help in new string[] { Text.PickHelp, Text.TintHelp, string.Format(Text.TintMore, "12345 props"), Text.CopyColorHelp, string.Format(Text.DidCopyColor, "B4552D"), Text.PasteColorHelp, Text.NoColorCopied, Text.PaintHelp, Text.PaintedHelp, Text.NoPart, Text.OwnHelp, Text.UndoHelp, Text.CodeHelp, Text.SliderHelp, Text.OldIsOn, Text.NoHarmony, Text.Damaged, Text.NoneSelected, string.Format(Text.Selected, "12345 props") })
            {
                UILabel l = null;
                foreach (UILabel x in All<UILabel>(Root)) if (l == null || Place(x).yMin > Place(l).yMin) l = x;
                if (!Fits(l, help)) cut += " | " + help;
            }
            foreach (UILabel l in All<UILabel>(Root)) if (!Fits(l, l.text)) cut += " | " + l.text;
            foreach (UIButton b in All<UIButton>(Root)) if (!Fits(b, b.text)) cut += " | " + b.text;
            foreach (UIComponent c in All<UIComponent>(Root))
            {
                Rect r = Place(c);
                bool shadow = c is UISlicedSprite && ((UISlicedSprite)c).spriteName == UiKit.Shadow;
                if (!shadow && (r.xMin < all.xMin - 0.6f || r.xMax > all.xMax + 0.6f || r.yMin < all.yMin - 0.6f || r.yMax > all.yMax + 0.6f)) cut += " | " + c.GetType().Name + " at " + r;
            }
            Check(cut == "", "there is room for every text" + cut);
            yield return PointAway();
            yield return Shoot("1 open");
        }

        private IEnumerator Painting()
        {
            yield return Slide(0, 0f); yield return Slide(1, 1f); yield return Slide(2, 1f);
            Check(Mod.Color == 0xFF0000, "the sliders give pure red: " + Mod.Color.ToString("X6"));
            Check(Colors.Store.Count == 1, "nothing is painted while nothing is selected");
            yield return Click(Button(Text.Paint));
            Check(Mod.Mode == Mode.Paint, "the paint tool is in the hand");
            yield return Point(Top(0));
            Input.Down = true;
            yield return Click(0);
            yield return Point(Top(1));
            yield return Point(Top(2));
            yield return Shoot("2 painting");
            Input.Down = false;
            yield return Frames(3);
            Check(Shows(0, 0xFF0000) && Shows(1, 0xFF0000) && Shows(2, 0xFF0000) && Shows(3, Own(3)), "three props are painted in one stroke, and the game draws them red");
            yield return Click(Button(Text.Undo));
            yield return Frames(2);
            Check(Shows(0, Own(0)) && Shows(1, Own(1)) && Shows(2, Own(2)), "one click takes the whole stroke back");

            yield return Click(Top(0));
            Input.Down = false;
            yield return Frames(3);
            Check(Shows(0, 0xFF0000), "a single click paints one");
            Check(Mod.Settings.Recent[0] == 0xFF0000, "the color is among the last ones");

            // Live: before the click, and while the slider is held.
            yield return Point(Top(3));
            yield return Frames(3);
            Check(Shows(3, 0xFF0000) && Colors.Store[_props[3]] < 0, "with Paint, the prop under the mouse shows the color before the click, and does not have it yet");
            yield return PointAway();
            yield return Frames(3);
            Check(Shows(3, Own(3)), "and has its own again when the mouse is gone");
            yield return Point(Bar(0), 0.5f, 0.5f);
            yield return Press(true);
            yield return Frames(2);
            int held = Mod.Color;
            Check(held != 0xFF0000 && Shows(0, held) && Shows(1, Own(1)), "the prop that was painted last follows the slider while it is held: " + Shade.Write(held));
            Check(Mod.Coloring, "and no frame lies over it");
            yield return Point(Bar(0), 0.25f, 0.5f);
            yield return Frames(2);
            Check(Mod.Color != held && Shows(0, Mod.Color), "in every picture");
            yield return Press(false);
            yield return Click(Button(Text.Undo));
            yield return Frames(2);
            Check(Shows(0, 0xFF0000), "the whole drag is one step back");
            yield return Slide(0, 0.6f);
            yield return Frames(2);
            Check(Mod.Color != 0xFF0000 && Shows(0, Mod.Color), "after that it still follows the slider");
            yield return Click(Swatch(0xFF0000));
            yield return Frames(2);
            Check(Mod.Color == 0xFF0000 && Shows(0, 0xFF0000), "one of the last colors changes it at once too");
            yield return Click(Button(Text.Paint));
            Check(Mod.Mode == Mode.None, "Paint is off");
            yield return Slide(0, 0.6f);
            yield return Frames(2);
            Check(Shows(0, Mod.Color) && Mod.Color != 0xFF0000, "and it follows the slider without Paint");
            yield return Click(Button(Text.Undo));
            yield return Click(Button(Text.Paint));
            yield return Click(Swatch(0xFF0000));
            yield return Frames(2);
            Check(Shows(0, 0xFF0000), "it is red again");
            yield return Click(City.Land(-20f, -90f));
            Input.Down = false;
            yield return Frames(3);
            Check(Mod.Painted.Count == 0, "a click on open land lets go of it");
            yield return Slide(0, 0.6f);
            yield return Frames(2);
            Check(Shows(0, 0xFF0000), "then the slider is for the next one");
            Check(Paintable.Is(_bench), "an asset without a second picture takes color everywhere");
            Material was = _bench.m_material;
            foreach (byte green in new byte[] { 255, 0 })
            {
                Texture2D second = new Texture2D(8, 8, TextureFormat.ARGB32, false, true);
                Color32[] dots = new Color32[64];
                for (int i = 0; i < 64; i++) dots[i] = new Color32(255, green, 0, 255);
                second.SetPixels32(dots); second.Apply();
                _bench.m_material = new Material(Shader.Find("Bench/Paints"));
                _bench.m_material.SetTexture("_ACIMap", second);
                Paintable.Forget();
                Check(Paintable.Is(_bench) == (green == 0), "a second picture with green " + green + (green == 0 ? " takes color" : " takes none"));
            }
            _bench.m_material = was;
            Paintable.Forget();
            // Color: a click only selects.
            yield return Click(Button(Text.Tint));
            yield return Click(Top(0));
            Input.Down = false;
            yield return Slide(0, 0.4f);
            yield return Frames(2);
            int first = Mod.Color;
            Check(Mod.Mode == Mode.Tint && first != 0xFF0000 && Shows(0, first), "a prop that is clicked follows the slider");
            yield return Click(Top(1));
            Input.Down = false;
            yield return Frames(3);
            Check(Shows(1, Own(1)) && Colors.Store[_props[1]] < 0 && Mod.Color == Own(1), "the next one keeps its own color when it is clicked, and the window shows that color");
            yield return Slide(0, 0.8f);
            yield return Frames(2);
            Check(Shows(1, Mod.Color) && Shows(0, first), "then it follows, and the first one does not");
            yield return Click(Top(7));
            Input.Down = false;
            yield return Frames(2);
            yield return Shortcut(KeyCode.LeftControl, KeyCode.C);
            Check(Mod.Copied == 0x112233, "Ctrl+C copies the color");
            yield return Click(Top(1));
            Input.Down = false;
            yield return Shortcut(KeyCode.LeftControl, KeyCode.V);
            yield return Frames(2);
            Check(Shows(1, 0x112233) && Shows(0, first), "Ctrl+V pastes it");
            yield return Shortcut(KeyCode.LeftControl, KeyCode.Z);
            yield return Frames(2);
            Check(!Shows(1, 0x112233), "Ctrl+Z takes it back");
            yield return Click(Button(Text.PasteColor));
            yield return Frames(2);
            Check(Shows(1, 0x112233), "the button pastes too");
            yield return Shoot("2b color");
            yield return Click(Button(Text.Own));
            yield return Frames(2);
            Check(Shows(1, Own(1)), "Reset gives it its own color");
            yield return Click(Top(0));
            Input.Down = false;
            yield return Click(Swatch(0xFF0000));
            yield return Click(Top(7));
            Input.Down = false;
            yield return Frames(2);
            Check(Mod.Color == 0x112233 && Mod.Mode == Mode.Tint && Shows(0, 0xFF0000), "the window shows the color of the prop that is clicked: " + Mod.Color.ToString("X6"));

            // Another prop that gets the number of a deleted one.
            ushort id = _props[0];
            PropManager.instance.ReleaseProp(id);
            Check(Colors.Store[id] < 0, "a deleted prop loses its color");
            _props[0] = Prop(_bench, City.Land(-60f, -50f));
            yield return Click(Button(Text.Undo));
            Check(Colors.Store[id] < 0 && Colors.Store[_props[0]] < 0, "taking the change back does not touch the new prop");
        }

        private IEnumerator Picking()
        {
            yield return Click(Button(Text.Pick));
            yield return Point(Top(7));
            yield return Shoot("3 picking");
            yield return Click(0);
            PropTool props = City.Tools.CurrentTool as PropTool;
            Check(props != null && props.m_prefab == _lamp && Mod.Mode == Mode.None, "a prop is picked and ready to build");
            ushort made = Prop(_lamp, City.Land(150f, -50f)), other = Prop(_bench, City.Land(170f, -50f));
            Check(Colors.Store[made] == 0x112233 && Colors.Store[other] < 0, "the next one gets the same color, and other kinds do not");
            PropManager.instance.ReleaseProp(made); PropManager.instance.ReleaseProp(other);

            yield return Shortcut(KeyCode.LeftControl, KeyCode.LeftShift, KeyCode.X);
            yield return Click(City.Land(-40f, 60f) + Vector3.up * 3f);
            BuildingTool houses = City.Tools.CurrentTool as BuildingTool;
            Check(houses != null && houses.m_prefab.name == "L1 2x2 Detached01", "a building is picked with the shortcut");
            yield return Shortcut(KeyCode.LeftControl, KeyCode.LeftShift, KeyCode.X);
            yield return Click(City.Land(-120f, 80f));
            NetTool roads = City.Tools.CurrentTool as NetTool;
            Check(roads != null && roads.m_prefab.name == "Basic Road", "a bridge gives the road on the ground: " + (roads == null || roads.m_prefab == null ? "nothing" : roads.m_prefab.name));
            ToolBase was = City.Tools.CurrentTool;
            yield return Shortcut(KeyCode.LeftControl, KeyCode.LeftShift, KeyCode.X);
            yield return Point(City.Land(-120f, 0f));
            yield return Click(1);
            Check(City.Tools.CurrentTool == was && Mod.Mode == Mode.None, "a right click gives the tool from before back");
            ToolsModifierControl.SetTool<DefaultTool>();
        }

        // Move It

        private static Instance Of(ushort prop) { return (Instance)new MoveableProp(new InstanceID { Prop = prop }); }

        /// <summary>Its tool is there, but asleep: only what it does to the city is in use.</summary>
        internal static void WakeMoveIt()
        {
            typeof(MoveItTool).Assembly.GetType("MoveIt.PropLayer").GetMethod("Initialise").Invoke(null, null);
            GameObject asleep = new GameObject("Move It");
            asleep.SetActive(false);
            MoveItTool.instance = asleep.AddComponent<MoveItTool>();
            FieldInfo panel = typeof(MoveItTool).GetField("m_debugPanel", Hidden);
            panel.SetValue(null, System.Runtime.Serialization.FormatterServices.GetUninitializedObject(panel.FieldType));
            foreach (string part in new string[] { "PO", "NS" }) { FieldInfo f = typeof(MoveItTool).GetField(part, Hidden); f.SetValue(null, Activator.CreateInstance(f.FieldType, true)); }
            if (ActionQueue.instance == null) ActionQueue.instance = new ActionQueue();
        }

        private IEnumerator WithMoveIt()
        {
            CS1Select.Link.Link.Connect();
            Check(MoveItTool.Integrations.Exists(delegate(MoveItIntegration.MoveItIntegrationBase i) { return i.ID == "CS1_Select.Colors"; }), "Move It knows the colors");
            MoveItLink.InUse = delegate { return true; };
            WakeMoveIt();
            HashSet<Instance> two = new HashSet<Instance>();
            two.Add(Of(_props[3])); two.Add(Of(_props[4]));
            MoveIt.Action.selection = two;
            yield return Frames(3);
            Check(Mod.Selected.Count == 2 && Mod.Color == Own(3) | Mod.Color == Own(4), "the window sees the two props that are selected");
            yield return Slide(1, 1f); yield return Slide(2, 1f); yield return Slide(0, 0.3333f);
            yield return Frames(3);
            int green = Mod.Color;
            Check(Shows(3, green) && Shows(4, green) && Shows(5, Own(5)), "both follow the sliders, and the rest do not");
            yield return PointAway();
            yield return Shoot("4 selected");
            Check(Colors.Store[_props[3]] == green, "painted with " + Shade.Write(green));

            // Three slides are three changes.
            for (int i = 0; i < 3; i++) ActionQueue.instance.Undo();
            yield return Frames(3);
            Check(Shows(3, Own(3)) && Shows(4, Own(4)), "Move It's own undo takes the colors back");
            for (int i = 0; i < 3; i++) ActionQueue.instance.Redo();
            yield return Frames(3);
            Check(Shows(3, green) && Shows(4, green), "and its redo gives them again");

            // Copies, with Move It's own code. A house without a color is in the selection too, because Prop Painter stopped there.
            MoveIt.Action.selection = new HashSet<Instance>(new Instance[] { new MoveableBuilding(new InstanceID { Building = 1 }, true), Of(_props[3]), Of(_props[5]) });
            HashSet<uint> old = Alive();
            DuplicateAction copy = new DuplicateAction();
            copy.moveDelta = new Vector3(0f, 0f, -40f);
            ActionQueue.instance.Push(copy);
            ActionQueue.instance.Do();
            yield return Frames(3);
            List<uint> made = new List<uint>();
            foreach (uint id in Alive()) if (!old.Contains(id)) made.Add(id);
            int painted = made.FindAll(delegate(uint id) { return Colors.Store[id] == green; }).Count;
            Check(made.Count == 2 && painted == 1, "a copy gets the color, and the copy of one without does not: " + made.Count + " copies, " + painted + " painted");

            // Delete and bring back.
            MoveIt.Action.selection = new HashSet<Instance>(new Instance[] { Of(_props[3]) });
            old = Alive();
            ActionQueue.instance.Push(new BulldozeAction());
            ActionQueue.instance.Do();
            // It deletes in the next step of the simulation.
            yield return Frames(3);
            Check(Alive().Count == old.Count - 1 && Colors.Store[_props[3]] < 0, "Move It deletes a painted prop: " + old.Count + " before, " + Alive().Count + " after, color " + Colors.Store[_props[3]]);
            HashSet<uint> less = Alive();
            ActionQueue.instance.Undo();
            uint back = 0;
            foreach (uint id in Alive()) if (!less.Contains(id)) back = id;
            Check(back != 0 && Colors.Store[back] == green, "it comes back with its color");
            _props[3] = (ushort)back;
            MoveIt.Action.selection = new HashSet<Instance>();
            yield return Frames(3);
        }

        private static HashSet<uint> Alive()
        {
            HashSet<uint> all = new HashSet<uint>();
            PropInstance[] props = PropManager.instance.m_props.m_buffer;
            for (uint i = 1; i < props.Length; i++) if (props[i].m_flags != 0) all.Add(i);
            return all;
        }

        // The city's file

        private IEnumerator Saving()
        {
            Mod.Change(0x00FF00); Mod.EndChange();
            Step s = new Step(Colors.Store, new uint[] { _props[5] });
            s.Paint(0x00FF00);
            Dictionary<uint, int> before = Now_();
            _data.OnSaveData();
            byte[] old = _file.All["PropPainter"];
            Check(SavedColors.OldColor(old, _props[5]) == 0x01FF01, "Prop Painter can still read the colors");

            yield return StopMod();
            Check(Colors.Store.Count == 0, "the next city starts without colors");
            // While the mod was off, one prop was replaced by another kind with the same number.
            ushort changed = _props[7];
            before.Remove(changed);
            PropManager.instance.m_props.m_buffer[changed].Info = _bench;
            _data.OnLoadData();
            yield return StartMod();
            Check(Equal(before, Now_()), "every color is the same after the city is saved and opened, also pure green");
            Check(Colors.Store[changed] < 0, "a prop of another kind does not take over a color");

            // Prop Painter has been in use in between, and has changed one.
            _data.OnSaveData();
            Store theirs = new Store(65536);
            theirs[_props[5]] = 0xABCDEF;
            _file.All["PropPainter"] = SavedColors.WriteOld(old, theirs);
            yield return StopMod();
            _data.OnLoadData();
            yield return StartMod();
            Check(Colors.Store.Count == 1 && Colors.Store[_props[5]] == 0xABCDEF, "changes made with Prop Painter in the meantime are used");

            // A damaged file is left as it is.
            yield return StopMod();
            byte[] bad = new byte[50];
            _file.All["CS1_Select.Colors"] = bad;
            Expect("[CS1_Select] The colors could not be read.");
            _data.OnLoadData();
            Check(Came && Colors.Problem == Text.Damaged, "damaged colors are noticed");
            _data.OnSaveData();
            Check(_file.All["CS1_Select.Colors"] == bad, "and not written over");
            _file.All.Remove("CS1_Select.Colors");
            _data.OnLoadData();
            yield return StartMod();
        }

        private static Dictionary<uint, int> Now_()
        {
            Dictionary<uint, int> all = new Dictionary<uint, int>();
            for (uint i = 1; i < Colors.Store.Room; i++) if (Colors.Store[i] >= 0) all[i] = Colors.Store[i];
            return all;
        }

        private static bool Equal(Dictionary<uint, int> a, Dictionary<uint, int> b)
        {
            if (a.Count != b.Count) return false;
            foreach (KeyValuePair<uint, int> p in a) if (!b.ContainsKey(p.Key) || b[p.Key] != p.Value) return false;
            return true;
        }

        private IEnumerator Ending()
        {
            // How long the game's own drawing of props takes with and without the mod.
            RenderManager.CameraInfo view = (RenderManager.CameraInfo)typeof(City).GetField("_view", Hidden).GetValue(City);
            PropManager props = PropManager.instance;
            double with = Time_(view, props);
            yield return StopMod();
            double without = Time_(view, props);
            Note("Drawing 20,000 props takes " + with.ToString("0.00") + " ms with the mod and " + without.ToString("0.00") + " ms without it.");
            yield return Frames(3);
            Check(UIView.Find(Window.RootName) == null && UIView.Find(OpenButton.RootName) == null && City.Tools.GetComponent<SelectTool>() == null, "nothing is left when the city closes");
            Check(Shows(5, Own(5)), "the game draws the props' own colors again");
        }

        private double Time_(RenderManager.CameraInfo view, PropManager props)
        {
            double best = double.MaxValue;
            for (int round = 0; round < 7; round++)
            {
                System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
                for (int i = 0; i < 20000; i++) props.m_props.m_buffer[_props[1]].RenderInstance(view, _props[1], -1);
                best = Math.Min(best, clock.Elapsed.TotalMilliseconds);
            }
            return best;
        }
    }
}
