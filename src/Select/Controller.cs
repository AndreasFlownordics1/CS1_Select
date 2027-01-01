using System;
using System.Collections.Generic;
using ColossalFramework.UI;
using UnityEngine;

namespace CS1Select
{
    public enum Mode { None, Pick, Tint, Paint, Move }

    /// <summary>Holds the parts together while a city is open.</summary>
    public class Controller : MonoBehaviour
    {
        public static Controller Current { get; private set; }

        public Settings Settings { get; private set; }
        public Mode Mode { get; private set; }
        /// <summary>The color in the window. None is the prop's own.</summary>
        public int Color { get; private set; }
        /// <summary>What is selected with Move.</summary>
        public Selection Selection { get; private set; }
        /// <summary>The props that are selected, here or in Move It.</summary>
        public List<uint> Selected { get; private set; }
        /// <summary>Nodes and roads inside a building can be selected by themselves.</summary>
        public bool Parts { get; set; }
        public readonly Underground Underground = new Underground();
        public string Message { get; private set; }

        private ToolController _tools;
        private SelectTool _tool;
        private MoveTool _move;
        private int _frame;
        private ToolBase _before;
        private Window _window;
        private OpenButton _button;
        /// <summary>The change that is being made while the mouse button is held.</summary>
        private Step _open;
        private readonly List<Step> _stroke = new List<Step>();
        /// <summary>What was painted or selected last. It follows every choice of color until the player takes something else or lets go of it.</summary>
        private List<uint> _painted = new List<uint>();
        /// <summary>The color that was copied, or none.</summary>
        public int Copied { get; private set; }
        private float _coloredAt = -10f;
        private float _saveAt = -1;
        private bool _failed;
        /// <summary>What the player has asked for while something else is under way.</summary>
        private readonly Queue<Action> _waiting = new Queue<Action>();
        private IStep _goTo;
        /// <summary>The objects of Procedural Objects are there.</summary>
        private bool _objects;

        public static void Begin()
        {
            try
            {
                Colors.Settle();
                Current = new GameObject("CS1_Select").AddComponent<Controller>();
                Current.Build();
            }
            catch (Exception e) { Mod.Fail("The mod could not start.", e); Stop(); }
        }

        public static void Stop()
        {
            Controller c = Current;
            Current = null;
            Hand.Forget();
            Objects.Forget();
            MoveStep.Forget();
            Things.Forget();
            Paintable.Forget();
            Colors.Keep(null, Shade.None);
            try { Patches.Remove(); }
            catch (Exception e) { Mod.Log("Harmony is not there. " + e.Message); }
            if (c == null) return;
            c.TearDown();
            Destroy(c.gameObject);
        }

        private void Build()
        {
            Settings = Mod.Load();
            Color = Settings.Color;
            Copied = Shade.None;
            Selected = new List<uint>();
            Selection = new Selection();
            if (Colors.On)
            {
                try { Patches.Apply(); }
                catch (Exception e) { Colors.Blame(Text.NoHarmony); Mod.Fail("Colors cannot be shown.", e); }
            }
            Objects.Begin();
            try { MoveItLink.Connect(); }
            catch (Exception e) { Mod.Fail("The connection to Move It failed.", e); }
            try { Others.Find(); }
            catch (Exception e) { Mod.Fail("The settings of other mods cannot be copied.", e); }
            _tools = ToolsModifierControl.toolController;
            _tool = _tools.gameObject.AddComponent<SelectTool>();
            _tool.Picked = delegate(InstanceID id) { Safely(delegate { Click(id); }); };
            _tool.LetGo = delegate { Safely(EndStroke); };
            _tool.Missed = delegate { Safely(LetGo); };
            _tool.Stopped = delegate { Safely(delegate { Use(Mode.None); }); };
            _move = (MoveTool)_tools.gameObject.AddComponent(MoveTool.Sort);
            _move.Owner = this;
            Selection.Changed = delegate { _move.Selected(Selection.All); };
            _window = new Window(this);
            _button = new OpenButton(this);
            Restart = MoveItLink.NeedsRestart;
            if (Restart) Mod.Log(Text.Restart);
        }

        /// <summary>Move It was turned on while the game ran, and the game has to start again before the two can work together.</summary>
        public bool Restart { get; private set; }

        private void TearDown()
        {
            try
            {
                if (_saveAt >= 0) Mod.Save(Settings);
                if (_move != null) _move.Stop();
                Work.Stop();
                MoveStep.Tick(true);
                if (InHand) Give();
                if (_tool != null) Destroy(_tool);
                if (_move != null) Destroy(_move);
                if (_window != null) _window.Destroy();
                if (_button != null) _button.Destroy();
            }
            catch (Exception e) { Mod.Fail("The mod could not clean up.", e); }
        }

        /// <summary>Runs what the player starts, so that an error never reaches the game. It is written down once.</summary>
        public void Safely(Action what)
        {
            try { what(); }
            catch (Exception e) { if (!_failed) Mod.Fail("Something failed.", e); _failed = true; }
        }

        private void Update() { Safely(Tick); }

        private void Tick()
        {
            if (!Shortcuts.Typing)
            {
                if (Shortcuts.Pressed(Settings.WindowKey)) ToggleWindow();
                if (Shortcuts.Pressed(Settings.PickKey)) Use(Mode == Mode.Pick ? Mode.None : Mode.Pick);
                // Move It is used to this key.
                if (Shortcuts.Pressed(Settings.MoveKey) && !(MoveItLink.There && Settings.MoveKey == Settings.MoveKeys[0])) Use(Mode == Mode.Move ? Mode.None : Mode.Move);
            }
            if (!Shortcuts.Typing && (Mode == Mode.Tint || Mode == Mode.Paint))
            {
                if (Shortcuts.Pressed("Ctrl+C")) CopyColor();
                else if (Shortcuts.Pressed("Ctrl+V")) PasteColor();
                else if (Shortcuts.Pressed("Ctrl+Z")) Undo();
                else if (Shortcuts.Pressed("Ctrl+Y")) Redo();
            }
            Objects.Tick();
            if (Objects.Ready != _objects) { _objects = !_objects; _window.Refresh(); }
            // The game or another mod can put the tool away at any time, or give it to the player.
            if (_tools.CurrentTool == _move) { if (Mode != Mode.Move) { Mode = Mode.Move; ShowWindow(); } }
            else if (Mode != Mode.None && _tools.CurrentTool != _tool) { Mode = Mode.None; _window.Refresh(); }
            if (Underground.Tick(Mode == Mode.Move, Settings.UnderKey)) _window.Refresh();
            MoveStep.Tick(false);
            Work.Tick();
            Next();
            Report();
            if (++_frame % 30 == 0) Selection.Clean();
            if (_window.Outdated) { bool open = _window.IsOpen; _window.Destroy(); _window = new Window(this); _window.Show(open); }
            if (_button.Outdated) { _button.Destroy(); _button = new OpenButton(this); }
            Preview();
            if (_window.IsOpen)
            {
                _painted.RemoveAll(delegate(uint id) { return !Things.There(new InstanceID { Prop = (ushort)id }); });
                List<uint> now = Mode == Mode.Move ? Props() : MoveItLink.There && MoveItLink.InUse() ? MoveItLink.Selected() : new List<uint>(_painted);
                if (Mode == Mode.Move) _painted = new List<uint>(now);
                if (now != null && !Same(now, Selected))
                {
                    Selected = now;
                    Dull = false;
                    // The window shows the color of what is selected, unless the player is changing it.
                    if (_open == null && now.Count > 0 && Mode != Mode.Paint) { int c = Colors.Now((ushort)now[0]); if (c >= 0) Color = c; }
                    _window.Refresh();
                }
            }
            _window.Tick();
            _button.Tick();
            if (_saveAt >= 0 && Time.realtimeSinceStartup > _saveAt) { _saveAt = -1; Mod.Save(Settings); }
        }

        /// <summary>With Paint, the prop under the mouse shows the color before the click.</summary>
        private void Preview()
        {
            ushort id = Mode == Mode.Paint && Colors.On ? _tool.Pointed : (ushort)0;
            Colors.Show(id, Color);
            _tool.Framed = id == 0 || !Paintable.Is(PropManager.instance.m_props.m_buffer[id].Info);
        }

        /// <summary>The player is choosing a color, and wants to see the things without a frame.</summary>
        public bool Coloring { get { return _open != null || Time.realtimeSinceStartup < _coloredAt + 2f; } }

        /// <summary>None of the props that got the color can show it.</summary>
        public bool Dull { get; private set; }

        private static bool NoneShows(ICollection<uint> props)
        {
            if (props.Count == 0) return false;
            foreach (uint id in props) if (Paintable.Is(PropManager.instance.m_props.m_buffer[id].Info)) return false;
            return true;
        }

        private List<uint> Props()
        {
            List<uint> props = new List<uint>();
            foreach (InstanceID id in Selection.All) if (id.Type == InstanceType.Prop) props.Add(id.Prop);
            return props;
        }

        /// <summary>Tells the player when something could not be moved.</summary>
        private void Report()
        {
            MoveStep s = Colors.Steps.Last as MoveStep;
            if (s == null) return;
            string error = s.TakeError();
            if (error == null) return;
            Mod.Log("Something could not be moved. " + error);
            Message = string.Format(Text.Failed, Text.Count(s.Failed, Text.OneThing, Text.ManyThings));
            _window.Refresh();
        }

        private static bool Same(List<uint> a, List<uint> b)
        {
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++) if (a[i] != b[i]) return false;
            return true;
        }

        public void SaveSoon() { _saveAt = Time.realtimeSinceStartup + 1f; }
        public void Refresh() { Message = null; if (_window != null) _window.Refresh(); if (_button != null) _button.Refresh(); }
        public void ToggleWindow()
        {
            Message = null;
            bool open = !_window.IsOpen;
            if (!open) { Use(Mode.None); LetGo(); }
            _window.Show(open);
            // The player can click a prop right away.
            if (open && Mode == Mode.None && Colors.On && !(MoveItLink.There && MoveItLink.InUse())) Use(Mode.Tint);
        }

        private void ShowWindow() { if (_window.IsOpen) _window.Refresh(); else _window.Show(true); }

        // Tools

        private bool InHand { get { return _tools.CurrentTool == _tool || _tools.CurrentTool == _move; } }

        public void Use(Mode mode)
        {
            Message = null;
            if (mode == Mode && mode != Mode.None) mode = Mode.None;
            if ((mode == Mode.Tint || mode == Mode.Paint) && !Colors.On) return;
            if (mode == Mode.Pick) LetGo();
            Dull = false;
            Mode = mode;
            if (mode == Mode.None) { if (InHand) Give(); }
            else
            {
                if (!InHand) _before = _tools.CurrentTool;
                _tool.PropsOnly = mode != Mode.Pick;
                _tool.Strokes = mode == Mode.Paint;
                WorldInfoPanel.HideAllWorldInfoPanels();
                _tools.CurrentTool = mode == Mode.Move ? (ToolBase)_move : _tool;
                if (mode == Mode.Move) ShowWindow();
            }
            _window.Refresh();
        }

        /// <summary>Gives the player the tool from before.</summary>
        private void Give() { _tools.CurrentTool = _before != null ? _before : ToolsModifierControl.GetTool<DefaultTool>(); _before = null; }

        private void Click(InstanceID id)
        {
            if (Mode == Mode.Pick)
            {
                PrefabInfo what = Hand.What(id);
                int color = id.Type == InstanceType.Prop && Colors.On && Settings.KeepColor ? Colors.Store[id.Prop] : Shade.None;
                Mode = Mode.None;
                if (what == null || !Hand.Take(what)) { Message = Text.CannotBuild; Give(); }
                else Colors.Keep(what as PropInfo, color);
                _before = null;
                _window.Refresh();
            }
            else if (id.Type == InstanceType.Prop && Mode == Mode.Tint)
            {
                // It is only selected, and keeps its color until another one is chosen.
                List<uint> now = new List<uint>();
                if (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)) now.AddRange(_painted);
                if (!now.Remove(id.Prop)) now.Add(id.Prop);
                Message = null;
                Dull = false;
                _painted = now;
                Selected = new List<uint>(now);
                int c = now.Count == 0 ? Shade.None : Colors.Now((ushort)now[now.Count - 1]);
                if (c >= 0) Color = c;
                _coloredAt = -10f;
                _window.Refresh();
            }
            else if (id.Type == InstanceType.Prop && Mode == Mode.Paint)
            {
                Step s = new Step(Colors.Store, new uint[] { id.Prop });
                s.Paint(Color);
                _stroke.Add(s);
                if (s.Changes) Colors.Redraw(s.Ids);
            }
        }

        /// <summary>Everything painted while the button was held is one change to take back.</summary>
        private void EndStroke()
        {
            if (_stroke.Count == 0) return;
            List<Step> parts = new List<Step>(_stroke);
            _stroke.Clear();
            foreach (Step s in parts) s.Undo();
            List<uint> ids = new List<uint>();
            foreach (Step s in parts) if (!ids.Contains(s.Ids[0])) ids.Add(s.Ids[0]);
            Step all = new Step(Colors.Store, ids);
            all.Paint(Color);
            _painted = ids;
            Selected = new List<uint>(ids);
            Dull = NoneShows(ids);
            if (all.Changes) Finish(all, false); else _window.Refresh();
        }

        // Colors

        /// <summary>The color in the window has changed, and the selected props follow. Call EndChange when the player lets go.</summary>
        public void Change(int color)
        {
            Color = color;
            Message = null;
            if (color >= 0) Settings.Color = color;
            if (Colors.On && Selected.Count > 0)
            {
                if (_open == null) _open = new Step(Colors.Store, Selected);
                _open.Paint(color);
                _coloredAt = Time.realtimeSinceStartup;
                Dull = NoneShows(Selected);
            }
            _window.Refresh();
        }

        public void EndChange()
        {
            Step s = _open;
            _open = null;
            if (s != null && s.Changes) { Finish(s, true); Mod.Log("Color " + (Color < 0 ? "of the asset" : Shade.Write(Color)) + " for " + s.Ids.Length + " chosen props."); }
            SaveSoon();
        }

        /// <summary>Remembers the color of what is selected, or else the one in the window.</summary>
        public void CopyColor()
        {
            int c = Color < 0 && Selected.Count > 0 ? Colors.Now((ushort)Selected[Selected.Count - 1]) : Color;
            if (c < 0) return;
            Copied = c;
            Message = string.Format(Text.DidCopyColor, Shade.Write(c));
            _window.Refresh();
        }

        /// <summary>Gives what is selected the color that was copied.</summary>
        public void PasteColor()
        {
            if (Copied < 0) { Message = Text.NoColorCopied; _window.Refresh(); return; }
            Change(Copied);
            EndChange();
        }

        /// <summary>The next color is not for the props that were painted last.</summary>
        private void LetGo()
        {
            _painted.Clear();
            Selected = new List<uint>();
            Dull = false;
            _window.Refresh();
        }

        /// <summary>The props that get the next color.</summary>
        public List<uint> Painted { get { return _painted; } }

        private void Finish(Step s, bool inMoveIt)
        {
            Colors.Steps.Add(s);
            Colors.Redraw(s.Ids);
            if (inMoveIt && MoveItLink.There) MoveItLink.Did(s);
            if (Color >= 0) Settings.Remember(Color);
            SaveSoon();
            _window.Refresh();
        }

        // Selecting, and what can be taken back

        public void Select(ICollection<InstanceID> ids)
        {
            InstanceID[] before = Selection.All;
            Message = null;
            if (!Selection.Set(ids)) return;
            Colors.Steps.Add(new SelectStep(Selection, before));
            _window.Refresh();
        }

        public void Moved(MoveStep s) { Moved(s, false); }

        /// <param name="joins">Whether nodes that have come close to others become one with them.</param>
        public void Moved(MoveStep s, bool joins)
        {
            Message = null;
            Colors.Steps.Add(s);
            _window.Refresh();
            if (joins) InTurn(delegate { JoinNow(s); });
        }

        private void JoinNow(MoveStep s)
        {
            List<Pair> pairs = null;
            Work.Simulation(delegate { pairs = s.Pairs(); });
            Work.Drawing(delegate
            {
                if (pairs == null || pairs.Count == 0) return;
                JoinStep j = new JoinStep(s, pairs);
                if (!Colors.Steps.Replace(s, j)) return;
                j.Finished = Finished;
                j.Do();
            });
            Work.Tick();
        }

        /// <summary>Things are on their way in or out of the city, and it is over in a few pictures.</summary>
        public bool Busy { get { return Work.Busy || _waiting.Count > 0 || _goTo != null || MoveStep.Waits; } }

        /// <summary>A copy hangs under the mouse.</summary>
        public bool Carrying { get { return _move != null && _move.Carrying; } }

        /// <summary>What the player is asked to click, or null.</summary>
        public string Asks { get { return _move != null && _move.Aiming ? _asks : null; } }
        private string _asks;

        /// <summary>The player is in the middle of something that a right click stops.</summary>
        public bool Between { get { return Carrying || Asks != null; } }

        // Arranging

        private void Ask(string what, Kind kinds, InstanceID first, Action<InstanceID> got)
        {
            if (Selection.Count == 0 || Mode != Mode.Move) return;
            _asks = what;
            Message = null;
            _move.Aim(kinds, first, delegate(InstanceID id) { Safely(delegate { got(id); }); });
            _window.Refresh();
        }

        /// <summary>The middle of something. A road goes from one height to another, and has the one between them.</summary>
        private static Vector3 Place(InstanceID id)
        {
            if (id.Type != InstanceType.NetSegment) return Things.At(id);
            NetSegment s = NetManager.instance.m_segments.m_buffer[id.NetSegment];
            NetNode[] nodes = NetManager.instance.m_nodes.m_buffer;
            return (nodes[s.m_startNode].m_position + nodes[s.m_endNode].m_position) * 0.5f;
        }

        public void Level()
        {
            Ask(Text.AskHeight, Kind.All, InstanceID.Empty, delegate(InstanceID id)
            {
                float y = Place(id).y;
                Arrange(new Plan { Did = Text.DidLevel, Cannot = Text.NoLevel, Ends = true, Make = delegate(List<Placed> all) { CS1Select.Arrange.Level(all, y); } });
            });
        }

        public void Ground() { Arrange(new Plan { Did = Text.DidGround, Cannot = Text.NoGround, Ends = true, Surface = true, Make = CS1Select.Arrange.Ground }); }

        /// <param name="between">Between two places the player clicks, and not the two that are farthest from each other.</param>
        public void Slope(bool between)
        {
            if (!between) { Arrange(new Plan { Did = Text.DidSlope, Cannot = Text.NoSlope, Ends = true, Make = CS1Select.Arrange.Slope }); return; }
            Ask(Text.AskFirst, Kind.All, InstanceID.Empty, delegate(InstanceID one)
            {
                Vector3 a = Place(one);
                Ask(Text.AskSecond, Kind.All, one, delegate(InstanceID two)
                {
                    Vector3 b = Place(two);
                    Arrange(new Plan { Did = Text.DidSlope, Cannot = Text.NoSlope, Ends = true, Make = delegate(List<Placed> all) { CS1Select.Arrange.Slope(all, a.x, a.y, a.z, b.x, b.y, b.z); } });
                });
            });
        }

        /// <param name="even">With the same distance between them.</param>
        public void Line(bool even)
        {
            bool follow = Settings.FollowLand;
            Arrange(new Plan { Did = Text.DidLine, Cannot = Text.NoLine, Ends = true, Straight = true, Make = delegate(List<Placed> all) { CS1Select.Arrange.Line(all, even, follow); } });
        }

        /// <param name="each">Each around itself, and not all of them as one.</param>
        public void Face(bool each)
        {
            Ask(Text.AskAngle, Kind.All & ~(Kind.Trees | Kind.Nodes), InstanceID.Empty, delegate(InstanceID id)
            {
                bool road = id.Type == InstanceType.NetSegment;
                float angle = road ? MoveTool.LineOf(id.NetSegment).Angle : Things.Angle(id);
                Plan p = new Plan { Did = Text.DidTurn, Cannot = Text.NoTurn, Ends = !each };
                if (each) p.Make = delegate(List<Placed> all) { CS1Select.Arrange.Face(all, angle, road); };
                else p.Make = delegate(List<Placed> all) { p.Whole = new Motion(0f, 0f, 0f, CS1Select.Arrange.Whole(all, angle, road) ?? 0f); };
                Arrange(p);
            });
        }

        public void Chance() { Arrange(new Plan { Did = Text.DidTurn, Cannot = Text.NoTurn, Make = delegate(List<Placed> all) { CS1Select.Arrange.Chance(all, new System.Random()); } }); }

        private void Arrange(Plan p) { if (Selection.Count > 0) InTurn(delegate { ArrangeNow(p); }); }

        private void ArrangeNow(Plan p)
        {
            _move.Stop();
            InstanceID[] ids = Selection.All;
            if (ids.Length == 0) return;
            MoveStep.Tick(true);
            MoveStep s = new MoveStep(ids, p, Settings.FollowLand);
            // When this has run, it has looked at everything.
            Work.Simulation(delegate { });
            Work.Drawing(delegate
            {
                if (s.Changes) { s.Do(); Moved(s); return; }
                string error = s.TakeError();
                if (error != null) Mod.Log("Something could not be arranged. " + error);
                Message = p.Cannot;
                _window.Refresh();
            });
            Work.Tick();
        }

        /// <summary>Makes a mirrored copy, in the line of a road the player clicks.</summary>
        public void Mirror() { if (Selection.Count > 0) InTurn(MirrorNow); }

        private void MirrorNow()
        {
            Grab(Selection.All, true, delegate(Blueprint b)
            {
                _asks = Text.AskMirror;
                _move.AimMirror(b, delegate(InstanceID id) { Safely(delegate { Reflect(id); }); });
            });
        }

        private void Reflect(InstanceID road)
        {
            Placing where = new Placing { Mirror = MoveTool.LineOf(road.NetSegment), Follow = Settings.FollowLand };
            InstanceID[] ids = Selection.All;
            // The road it is mirrored in would only come to lie on itself.
            if (Selection.Has(road)) ids = Array.FindAll(ids, delegate(InstanceID i) { return i != road; });
            // The city can have changed while the player was looking for the road.
            InTurn(delegate { Grab(ids, true, delegate(Blueprint b) { Place(b, where); }); });
        }

        /// <summary>One at a time, in the order the player asked.</summary>
        private void InTurn(Action what)
        {
            _waiting.Enqueue(what);
            Next();
        }

        private void Next()
        {
            while (!Work.Busy)
            {
                if (_goTo != null) Toward();
                else if (_waiting.Count > 0) _waiting.Dequeue()();
                else return;
            }
        }

        public void Delete() { InTurn(DeleteNow); }

        private void DeleteNow()
        {
            _move.Stop();
            if (Selection.Count > 0) Start(new DeleteStep(Selection.All));
        }

        /// <summary>Puts a copy of what is selected under the mouse.</summary>
        public void Copy() { InTurn(CopyNow); }

        private void CopyNow() { Grab(Selection.All, true, delegate(Blueprint b) { _copied = b; _move.Carry(b); }); }

        /// <summary>What was copied the last time. It stays until something else is copied, also when the first ones are gone.</summary>
        private Blueprint _copied;

        /// <summary>Puts what was copied the last time under the mouse again.</summary>
        public void Paste() { InTurn(PasteNow); }

        private void PasteNow()
        {
            if (Mode != Mode.Move) return;
            if (_copied == null) { Tell(Text.NothingCopied); return; }
            _move.Carry(_copied);
            Tell(null);
        }

        /// <summary>Remembers things so that they can be copied, and asks the other mods about them.</summary>
        /// <param name="objects">Also those from Procedural Objects. In a file there is no place for them.</param>
        private void Grab(InstanceID[] ids, bool objects, Action<Blueprint> then)
        {
            _move.Stop();
            if (ids.Length == 0) { Message = Text.CannotCopy; _window.Refresh(); return; }
            MoveStep.Tick(true);
            Blueprint b = null;
            Work.Simulation(delegate { b = Blueprint.ToCopy(ids); });
            Work.Drawing(delegate
            {
                if (b == null || Mode != Mode.Move) return;
                if (objects) { MoveStep.Catch(); b.Add(new Objects.Copied(ids)); }
                if (b.Count == 0) Message = !objects && Objects.Among(ids).Count > 0 ? Text.OnlyObjects : Text.CannotCopy;
                else { b.Ask(); Message = null; then(b); }
                _window.Refresh();
            });
            Work.Tick();
        }

        // Files

        private SavedFiles _files;
        public SavedFiles Files { get { return _files ?? (_files = new SavedFiles(Mod.SavedPath)); } }

        /// <summary>What the player has been told about, and has to click once more to do.</summary>
        private string _sure;

        /// <summary>True the second time in a row it is asked about the same.</summary>
        private bool Sure(string what, string question)
        {
            bool sure = _sure == what;
            _sure = sure ? null : what;
            if (!sure) Tell(question);
            return sure;
        }

        private void Tell(string message) { Message = message; _window.Refresh(); }

        /// <summary>Saves what is selected. A file that is there already is only replaced when it is asked for twice.</summary>
        public void Save(string name)
        {
            string proper = SavedFiles.Proper(name);
            if (proper == null) { Tell(Text.BadName); return; }
            if (Selection.Count == 0) { Tell(Text.Gone); return; }
            if (Files.Has(proper) && !Sure("save " + proper, Text.SureSave)) return;
            _sure = null;
            InTurn(delegate { InstanceID[] ids = Selection.All; Grab(ids, false, delegate(Blueprint b)
            {
                try { Files.Save(proper, b.Write()); Message = string.Format(Objects.Among(ids).Count > 0 ? Text.DidSaveRest : Text.DidSave, proper); }
                catch (Exception e) { Mod.Log("The selection could not be saved. " + e); Message = Text.CannotSave; }
                _window.FilesChanged();
            }); });
        }

        /// <param name="there">Where it was saved, and not under the mouse.</param>
        public void Load(string name, bool there) { _sure = null; InTurn(delegate { LoadNow(name, there); }); }

        private void LoadNow(string name, bool there)
        {
            if (Mode != Mode.Move) return;
            _move.Stop();
            Blueprint b;
            List<string> missing = new List<string>();
            try { b = Blueprint.Read(Files.Load(name), missing); }
            catch (Exception e) { Mod.Log("The file " + name + " could not be read. " + e); Tell(Text.CannotLoad); return; }
            string list = string.Join(", ", missing.ToArray());
            if (missing.Count > 0) Mod.Log("The file " + name + " needs assets that are not here: " + list + ".");
            if (b.Count == 0) { Tell(missing.Count > 0 ? string.Format(Text.NothingLeft, list) : Text.Empty); return; }
            string less = missing.Count == 0 ? null : string.Format(Text.Missing, Text.Count(missing.Count, Text.OneAsset, Text.ManyAssets), list);
            if (there) { _less = less; Place(b, new Placing { Middle = b.Middle, Follow = Settings.FollowLand }); }
            else { _move.Carry(b); Tell(less); }
        }

        /// <summary>What was not in the file that is being put into the city.</summary>
        private string _less;

        public void Remove(string name)
        {
            if (!Sure("delete " + name, string.Format(Text.SureRemove, name))) return;
            try { Files.Remove(name); Message = string.Format(Text.DidRemove, name); }
            catch (Exception e) { Mod.Log("The file " + name + " could not be deleted. " + e); Message = Text.CannotRemove; }
            _window.FilesChanged();
        }

        /// <summary>The player has clicked with a copy in the hand.</summary>
        public void Place(Blueprint b, Placing where) { InTurn(delegate { Start(new CopyStep(b, where, Settings.Join, Selection.All)); }); }

        private void Start(CityStep s)
        {
            s.Finished = Finished;
            Message = null;
            // It has to be in the list first, because the numbers in the whole list are changed on the way.
            Colors.Steps.Add(s);
            s.Do();
            Work.Tick();
            _window.Refresh();
        }

        private void Finished(CityStep s, InstanceID[] show)
        {
            Selection.Set(new List<InstanceID>(show).FindAll(Things.There));
            if (s.Error != null) Mod.Log("Something could not be made or removed. " + s.Error);
            Message = s.Failed > 0 ? string.Format(Text.NotDone, Text.Count(s.Failed, Text.OneThing, Text.ManyThings)) : _less;
            _less = null;
            _window.Refresh();
        }

        public void Undo() { if (Between) { _move.Stop(); Refresh(); } else InTurn(UndoNow); }
        public void Redo() { if (Between) { _move.Stop(); Refresh(); } else InTurn(RedoNow); }

        private void UndoNow()
        {
            // First what the player is in the middle of.
            _move.Stop();
            IStep s = Colors.Steps.Last;
            if (s == null) return;
            s.Undo();
            After(s);
        }

        private void RedoNow()
        {
            // First what the player is in the middle of.
            _move.Stop();
            IStep s = Colors.Steps.Next;
            if (s == null) return;
            s.Do();
            After(s);
        }

        /// <summary>Takes back or does again until this is the last one that is done.</summary>
        public void GoTo(IStep to) { InTurn(delegate { _move.Stop(); _goTo = to; _back = to.Done; }); }

        private bool _back;

        private void Toward()
        {
            if (_back ? Colors.Steps.Last == _goTo || Colors.Steps.Last == null : _goTo.Done || Colors.Steps.Next == null) _goTo = null;
            else if (_back) UndoNow();
            else RedoNow();
        }

        private void After(IStep s)
        {
            Step color = s as Step;
            if (color != null) { Colors.Redraw(color.Ids); _coloredAt = Time.realtimeSinceStartup; }
            MoveStep move = s as MoveStep;
            // What has moved is what the player wants to see.
            if (move != null) Selection.Set(new List<InstanceID>(move.Ids).FindAll(Things.There));
            Message = null;
            // The first part of it can begin at once.
            Work.Tick();
            _window.Refresh();
        }
    }

    public static class Shortcuts
    {
        /// <summary>True while the player types a name or answers a question.</summary>
        public static bool Typing { get { return UIView.HasInputFocus() || UIView.HasModalInput(); } }

        /// <param name="name">Such as Ctrl+Shift+S. The last part is the key.</param>
        public static bool Pressed(string name)
        {
            if (name == Settings.NoKey) return false;
            string key = name.Substring(name.LastIndexOf('+') + 1);
            if (!Went((KeyCode)Enum.Parse(typeof(KeyCode), key))) return false;
            return Held(KeyCode.LeftControl, KeyCode.RightControl) == name.Contains("Ctrl") && Held(KeyCode.LeftShift, KeyCode.RightShift) == name.Contains("Shift") && Held(KeyCode.LeftAlt, KeyCode.RightAlt) == name.Contains("Alt");
        }

        /// <summary>True in the picture where the key goes down.</summary>
        public static bool Went(KeyCode key) { return Input.GetKeyDown(key); }

        /// <summary>The key itself is down, whatever is held with it.</summary>
        public static bool Holds(string name) { return name != Settings.NoKey && Input.GetKey((KeyCode)Enum.Parse(typeof(KeyCode), name.Substring(name.LastIndexOf('+') + 1))); }

        private static bool Held(KeyCode a, KeyCode b) { return Input.GetKey(a) || Input.GetKey(b); }
    }
}
