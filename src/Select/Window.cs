using System;
using System.Collections.Generic;
using ColossalFramework.UI;
using UnityEngine;

namespace CS1Select
{
    /// <summary>The window: four tools, the color with its sliders, the last colors, and a line of help at the bottom.</summary>
    public class Window
    {
        public const string RootName = "CS1_Select_Window";
        public const float Width = 340, Height = 408, MoreHeight = 418, Pad = 20, Inner = Width - 2 * Pad;
        private const float HelpSize = 12, HelpHigh = 50, SwatchSize = 30;

        /// <summary>A bar that shows the colors it can give.</summary>
        private class Slider
        {
            public const int Steps = 64;
            public UIPanel Area;
            public Texture2D Colors;
            public UISlicedSprite Knob;
            public float At = -1;
        }

        private static readonly string[] Names = { Text.Hue, Text.Much, Text.Light };
        private static readonly Mode[] Modes = { Mode.Move, Mode.Pick, Mode.Tint, Mode.Paint };
        private const int Lines = 4;

        private readonly Controller _controller;
        private readonly UiKit _kit;
        private readonly UIPanel _root;
        private readonly UIButton[] _modes = new UIButton[4], _recent = new UIButton[Settings.Recents];
        private readonly Slider[] _sliders = new Slider[3];
        private readonly UISlicedSprite _shadow, _sheet;
        private UISlicedSprite _color;
        private UIPanel _more, _foot;
        private readonly UIButton[] _kinds = new UIButton[Filter.Order.Length], _lines = new UIButton[Lines];
        private UIButton _everything, _under, _follow, _snap, _join, _parts, _redo, _copy, _delete, _files, _save;
        /// <summary>The files take the place of the buttons that arrange, and of the history.</summary>
        private const int Rows = 7;
        private UIPanel _saved, _rest;
        private UITextField _name;
        private UILabel _noFiles;
        private readonly UIButton[] _loads = new UIButton[Rows], _removes = new UIButton[Rows];
        private readonly UILabel[] _dates = new UILabel[Rows];
        private List<SavedFiles.One> _all = new List<SavedFiles.One>();
        private int _first;
        private readonly UIButton[] _arrange = new UIButton[8];
        private readonly IStep[] _steps = new IStep[Lines];
        private UILabel _nothing;
        private UITextField _code;
        private UIButton _own, _undo, _copyColor, _pasteColor;
        private UILabel _help;
        private string _pointed;
        private int _held = -1, _shown = -2;
        private float _h = 0.05f, _s = 0.7f, _v = 0.7f;

        public Window(Controller controller)
        {
            _controller = controller;
            _kit = new UiKit(1f);
            _root = _kit.Root<UIPanel>(RootName, Width, Height);
            _root.isVisible = false;
            _root.canFocus = true;
            _root.eventMouseWheel += delegate(UIComponent c, UIMouseEventParameter e) { e.Use(); };
            _root.eventKeyDown += OnKey;
            const float around = UiKit.ShadowSize;
            _shadow = _kit.Shape(_root, UiKit.Shadow, new Color(0f, 0f, 0f, 0.66f), -around, 8 - around, Width + 2 * around, Height + 2 * around);
            _sheet = _kit.Shape(_root, UiKit.Sheet, UiKit.Ground, 0, 0, Width, Height);
            BuildHeader();

            string[] texts = { Text.Move, Text.Pick, Text.Tint, Text.Paint }, helps = { Text.MoveHelp, Text.PickHelp, Text.TintHelp, Text.PaintHelp };
            float[] wides = { 69, 69, 69, 69 };
            float left = Pad;
            for (int i = 0; i < Modes.Length; i++)
            {
                Mode mode = Modes[i];
                _modes[i] = _kit.Framed(_root, texts[i], 13, left, 54, wides[i], 30, Do(delegate { controller.Use(mode); }));
                Explain(_modes[i], helps[i]);
                left += wides[i] + 8;
            }

            _color = _kit.Shape(_root, UiKit.Box, UiKit.Light, Pad, 102, 34, 34);
            _code = _kit.Field(_root, "", 13, Pad + 40, 102, 68, 34, 7, delegate(string text)
            {
                int c = Shade.Read(text);
                if (c >= 0) controller.Safely(delegate { controller.Change(c); controller.EndChange(); });
                _shown = -2;
                _root.Focus();
                Refresh();
            });
            Explain(_code, Text.CodeHelp);
            _own = _kit.Framed(_root, Text.Own, 12, Pad + 250, 102, Inner - 250, 34, Do(delegate { controller.Change(Shade.None); controller.EndChange(); }));
            Explain(_own, Text.OwnHelp);
            _copyColor = _kit.Framed(_root, Text.CopyColor, 12, Pad + 114, 102, 78, 34, Do(controller.CopyColor));
            Explain(_copyColor, Text.CopyColorHelp);
            _pasteColor = _kit.Framed(_root, Text.PasteColor, 12, Pad + 198, 102, 46, 34, Do(controller.PasteColor));
            Explain(_pasteColor, Text.PasteColorHelp);

            for (int i = 0; i < 3; i++) _sliders[i] = BuildSlider(i, 150 + i * 42);

            const float gap = (Inner - Settings.Recents * SwatchSize) / (Settings.Recents - 1);
            for (int i = 0; i < _recent.Length; i++)
            {
                int which = i;
                UIButton b = _recent[i] = _kit.Button(_root, "", 12, Pad + i * (SwatchSize + gap), 284, SwatchSize, SwatchSize, Do(delegate
                {
                    controller.Change(controller.Settings.Recent[which]);
                    controller.EndChange();
                }));
                b.normalBgSprite = b.hoveredBgSprite = b.pressedBgSprite = b.focusedBgSprite = UiKit.Box;
                Explain(b, Text.RecentHelp);
            }

            BuildMore();
            _foot = _kit.Area(_root, 0, 328, Width, Height - 328);
            _kit.Rule(_foot, Pad, 0, Inner);
            _help = _kit.Label(_foot, "", HelpSize, false, UiKit.Soft, Pad, 10, Inner - 80, HelpHigh, UIHorizontalAlignment.Left);
            _undo = _kit.Framed(_foot, Text.Undo, 13, Width - Pad - 68, 16, 68, 30, Do(controller.Undo));
            Explain(_undo, Text.UndoHelp);
            Refresh();
        }

        private Action Do(Action what) { return delegate { _controller.Safely(what); }; }

        public bool IsOpen { get { return _root.isVisible; } }
        public bool Outdated { get { return _kit.Outdated; } }

        public void Destroy()
        {
            if (_root != null) { _root.isVisible = false; UnityEngine.Object.Destroy(_root.gameObject); }
            _kit.Destroy();
        }

        public void Show(bool open)
        {
            _root.isVisible = open;
            if (!open) { EndSlide(); return; }
            Place(false);
            Refresh();
            _root.BringToFront();
            _root.Focus();
        }

        private void BuildHeader()
        {
            UIPanel header = _kit.Area(_root, 0, 0, Width, 50);
            Grip drag = UiKit.Add<Grip>(header);
            drag.target = _root;
            drag.constrainToScreen = false;
            _kit.Put(drag, 0, 0, Width, 50);
            drag.Dropped = delegate
            {
                Settings s = _controller.Settings;
                s.HasPosition = true;
                s.WindowX = _root.relativePosition.x;
                s.WindowY = _root.relativePosition.y;
                Place(true);
                _controller.SaveSoon();
            };
            _kit.Label(header, Text.Title, 16, true, UiKit.Light, Pad, 13, 200, 24, UIHorizontalAlignment.Left);
            Explain(_kit.IconButton(header, UiKit.Close, Width - Pad - 21, 13, Do(_controller.ToggleWindow)), Text.CloseHelp);
        }

        /// <summary>What belongs to Move, and is only there while it is on.</summary>
        private void BuildMore()
        {
            _more = _kit.Area(_root, 0, 328, Width, MoreHeight);
            _more.isVisible = false;
            _kit.Rule(_more, Pad, 0, Inner);
            _kit.Label(_more, Text.Filters, 12, false, UiKit.Soft, Pad, 9, Inner - 182, 16, UIHorizontalAlignment.Left);
            const float gap = 6, quarter = (Inner - 3 * gap) / 4, third = (Inner - 2 * gap) / 3;
            _everything = _kit.Framed(_more, Text.Everything, 12, Pad + 3 * (quarter + gap), 4, quarter, 22, Do(delegate { _controller.Settings.Filter.Wanted = Kind.All; _controller.SaveSoon(); Refresh(); }));
            Explain(_everything, Text.EverythingHelp);
            _under = _kit.Framed(_more, Text.Under, 12, Pad + 3 * (quarter + gap) - gap - 96, 4, 96, 22, Do(delegate { _controller.Underground.Kept = !_controller.Underground.Kept; Refresh(); }));
            string key = _controller.Settings.UnderKey;
            Explain(_under, key == Settings.NoKey ? Text.UnderHelpNoKey : string.Format(Text.UnderHelp, key));
            for (int i = 0; i < _kinds.Length; i++)
            {
                Kind kind = Filter.Order[i];
                bool net = (kind & Kind.Networks) != 0;
                int at = net ? i - 8 : i;
                _kinds[i] = _kit.Framed(_more, Text.Kinds[i], 12, Pad + at % 4 * (quarter + gap), (net ? 98 : 30) + at / 4 * 32, quarter, 26, Do(delegate
                {
                    _controller.Settings.Filter.Click(kind, Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl), Time.realtimeSinceStartup);
                    _controller.SaveSoon();
                    Refresh();
                }));
                bool elsewhere = !Things.HasProps && (kind == Kind.Props || kind == Kind.Decals);
                _kinds[i].isEnabled = !elsewhere;
                Explain(_kinds[i], elsewhere ? Text.PropsElsewhere : kind == Kind.Objects ? Text.ObjectsHelp : Text.OnlyHelp);
            }
            _parts = _kit.Framed(_more, Text.Parts, 12, Pad + 3 * (quarter + gap), 130, quarter, 26, Do(delegate { _controller.Parts = !_controller.Parts; Refresh(); }));
            Explain(_parts, Text.PartsHelp);
            _follow = _kit.Framed(_more, Text.Follow, 12, Pad, 168, third, 26, Do(delegate { _controller.Settings.FollowLand = !_controller.Settings.FollowLand; _controller.SaveSoon(); Refresh(); }));
            Explain(_follow, Text.FollowHelp);
            _copy = _kit.Framed(_more, Text.Copy, 12, Pad + third + gap, 168, third, 26, Do(_controller.Copy));
            Explain(_copy, Text.CopyHelp);
            _delete = _kit.Framed(_more, Text.Delete, 12, Pad + 2 * (third + gap), 168, third, 26, Do(_controller.Delete));
            Explain(_delete, Text.DeleteHelp);
            _snap = _kit.Framed(_more, Text.Snap, 12, Pad, 200, third, 26, Do(delegate { _controller.Settings.Snap = !_controller.Settings.Snap; _controller.SaveSoon(); Refresh(); }));
            Explain(_snap, Text.SnapHelp);
            _join = _kit.Framed(_more, Text.Join, 12, Pad + third + gap, 200, third, 26, Do(delegate { _controller.Settings.Join = !_controller.Settings.Join; _controller.SaveSoon(); Refresh(); }));
            Explain(_join, Text.JoinHelp);
            _files = _kit.Framed(_more, Text.Files, 12, Pad + 2 * (third + gap), 200, third, 26, Do(delegate { ShowFiles(!_saved.isVisible); }));
            Explain(_files, Text.FilesHelp);
            _rest = _kit.Area(_more, 0, 232, Width, MoreHeight - 232);
            BuildFiles();
            string[] texts = { Text.Level, Text.Ground, Text.Slope, Text.Line, Text.Each, Text.Together, Text.Chance, Text.Mirror };
            string[] helps = { Text.LevelHelp, Text.GroundHelp, Text.SlopeHelp, Text.LineHelp, Text.EachHelp, Text.TogetherHelp, Text.ChanceHelp, Text.MirrorHelp };
            Action[] does = { _controller.Level, _controller.Ground, delegate { _controller.Slope(Shift); }, delegate { _controller.Line(!Shift); }, delegate { _controller.Face(true); }, delegate { _controller.Face(false); }, _controller.Chance, _controller.Mirror };
            for (int i = 0; i < _arrange.Length; i++)
            {
                _arrange[i] = _kit.Framed(_rest, texts[i], 12, Pad + i % 4 * (quarter + gap), i / 4 * 32, quarter, 26, Do(does[i]));
                Explain(_arrange[i], helps[i]);
            }
            _redo = _kit.Framed(_rest, Text.Redo, 13, Width - Pad - 68, 64, 68, 26, Do(_controller.Redo));
            Explain(_redo, Text.RedoHelp);
            _kit.Label(_rest, Text.History, 12, false, UiKit.Soft, Pad, 72, 160, 16, UIHorizontalAlignment.Left);
            _nothing = _kit.Label(_rest, Text.NoHistory, 12, false, UiKit.Faint, Pad, 96, Inner, 16, UIHorizontalAlignment.Left);
            for (int i = 0; i < Lines; i++)
            {
                int which = i;
                _lines[i] = _kit.Button(_rest, "", 12, Pad, 94 + i * 22, Inner, 22, Do(delegate { if (_steps[which] != null) _controller.GoTo(_steps[which]); }));
                _lines[i].textHorizontalAlignment = UIHorizontalAlignment.Left;
                Explain(_lines[i], Text.HistoryHelp);
            }
        }

        private void BuildFiles()
        {
            _saved = _kit.Area(_more, 0, 232, Width, MoreHeight - 232);
            _saved.isVisible = false;
            _name = _kit.Field(_saved, Text.FileName, 12, Pad, 0, Inner - 74, 26, SavedFiles.Longest, delegate { Ask(delegate { _controller.Save(_name.text); }); _root.Focus(); });
            Explain(_name, Text.FileNameHelp);
            _save = _kit.Framed(_saved, Text.Save, 13, Width - Pad - 68, 0, 68, 26, Do(delegate { Ask(delegate { _controller.Save(_name.text); }); }));
            Explain(_save, Text.SaveHelp);
            _noFiles = _kit.Label(_saved, Text.NoFiles, 12, false, UiKit.Faint, Pad, 36, Inner, 16, UIHorizontalAlignment.Left);
            for (int i = 0; i < Rows; i++)
            {
                int which = i;
                float y = 32 + i * 21;
                _loads[i] = _kit.Button(_saved, "", 12, Pad, y, Inner - 24, 21, Do(delegate { if (_first + which < _all.Count) Ask(delegate { _controller.Load(_all[_first + which].Name, Shift); }); }));
                _loads[i].textHorizontalAlignment = UIHorizontalAlignment.Left;
                UiKit.Ink(_loads[i], UiKit.Light);
                // The names are cut when they are long, so the whole one is told here.
                _loads[i].eventMouseEnter += delegate { if (_first + which < _all.Count) _pointed = _all[_first + which].Name + ". " + Text.LoadHelp; ShowHelp(); };
                _loads[i].eventMouseLeave += delegate { _pointed = null; ShowHelp(); };
                _dates[i] = _kit.Label(_loads[i], "", 12, false, UiKit.Faint, Inner - 24 - 80, 2, 76, 17, UIHorizontalAlignment.Right);
                _removes[i] = _kit.IconButton(_saved, UiKit.Close, Width - Pad - 21, y - 2, Do(delegate { if (_first + which < _all.Count) Ask(delegate { _controller.Remove(_all[_first + which].Name); }); }));
                Explain(_removes[i], Text.RemoveHelp);
            }
            _saved.eventMouseWheel += delegate(UIComponent c, UIMouseEventParameter e) { e.Use(); _first -= Math.Sign(e.wheelDelta); RefreshFiles(); };
        }

        /// <summary>The answer has to be seen, although the mouse still points at the button.</summary>
        private void Ask(Action what) { _pointed = null; what(); ShowHelp(); }

        private void ShowFiles(bool on)
        {
            _saved.isVisible = on;
            _rest.isVisible = !on;
            if (on) { _first = 0; FilesChanged(); } else Refresh();
        }

        /// <summary>Looks in the folder again. The files can be changed by Move It too, so it is done each time they are shown.</summary>
        public void FilesChanged()
        {
            if (_saved.isVisible)
            {
                try { _all = _controller.Files.List(); }
                catch (Exception e) { _all = new List<SavedFiles.One>(); Mod.Log("The folder with the files could not be read. " + e.Message); }
            }
            Refresh();
        }

        private void RefreshFiles()
        {
            _first = Mathf.Clamp(_first, 0, Mathf.Max(0, _all.Count - Rows));
            for (int i = 0; i < Rows; i++)
            {
                bool there = _first + i < _all.Count;
                _loads[i].isVisible = _removes[i].isVisible = there;
                if (!there) continue;
                SavedFiles.One f = _all[_first + i];
                _loads[i].text = _kit.Fit(f.Name, 12, false, Inner - 24 - 92);
                _dates[i].text = f.Date.ToString("yyyy-MM-dd");
            }
            _noFiles.isVisible = _all.Count == 0;
            _save.isEnabled = _controller.Selection.Count > 0;
        }

        private static bool Shift { get { return Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift); } }

        /// <summary>Makes room for what belongs to Move, or takes the room away.</summary>
        private void Fit(bool more)
        {
            if (_more.isVisible == more) return;
            _more.isVisible = more;
            float high = Height + (more ? MoreHeight : 0);
            const float around = UiKit.ShadowSize;
            _root.size = new Vector2(_root.size.x, Mathf.Round(high * _kit.Scale));
            _kit.Put(_shadow, -around, 8 - around, Width + 2 * around, high + 2 * around);
            _kit.Put(_sheet, 0, 0, Width, high);
            _kit.Put(_foot, 0, high - (Height - 328), Width, Height - 328);
            if (_root.isVisible) Place(false);
        }

        private void RefreshMore()
        {
            Settings s = _controller.Settings;
            for (int i = 0; i < _kinds.Length; i++) Mark(_kinds[i], s.Filter.Has(Filter.Order[i]));
            // Without the other mod there is nothing to turn on or off.
            _kinds[Array.IndexOf(Filter.Order, Kind.Objects)].isVisible = Objects.Ready;
            Mark(_under, _controller.Underground.Kept);
            Mark(_everything, s.Filter.Wanted == Kind.All);
            Mark(_parts, _controller.Parts);
            Mark(_follow, s.FollowLand);
            Mark(_snap, s.Snap);
            Mark(_join, s.Join);
            List<IStep> all = Colors.Steps.List;
            // The last one that is done is always among the lines, and so is one that can be done again.
            int done = all.FindIndex(delegate(IStep x) { return x.Done; }), first = Mathf.Clamp((done < 0 ? all.Count : done) - 2, 0, Mathf.Max(0, all.Count - Lines));
            for (int i = 0; i < Lines; i++)
            {
                IStep step = _steps[i] = first + i < all.Count ? all[first + i] : null;
                _lines[i].isVisible = step != null;
                if (step == null) continue;
                _lines[i].text = step.What;
                UiKit.Ink(_lines[i], step.Done ? UiKit.Light : UiKit.Faint);
            }
            _nothing.isVisible = all.Count == 0;
            _copy.isEnabled = _delete.isEnabled = _controller.Selection.Count > 0;
            foreach (UIButton b in _arrange) b.isEnabled = _copy.isEnabled;
            _redo.isEnabled = Colors.Steps.Next != null;
            Mark(_files, _saved.isVisible);
            if (_saved.isVisible) RefreshFiles();
        }

        private static void Mark(UIButton b, bool on) { UiKit.Choose(b, on); UiKit.Ink(b, on ? UiKit.Light : UiKit.Faint); }

        private Slider BuildSlider(int which, float top)
        {
            Slider s = new Slider();
            _kit.Label(_root, Names[which], 12, false, UiKit.Soft, Pad, top, Inner, 16, UIHorizontalAlignment.Left);
            s.Area = _kit.Area(_root, Pad, top + 18, Inner, 18);
            s.Colors = _kit.Own(new Texture2D(Slider.Steps, 1, TextureFormat.ARGB32, false));
            s.Colors.wrapMode = TextureWrapMode.Clamp;
            _kit.Picture(s.Area, s.Colors, 0, 4, Inner, 10);
            s.Knob = _kit.Shape(s.Area, UiKit.Dot, UiKit.Light, 0, 1, 16, 16);
            s.Area.eventMouseDown += delegate(UIComponent c, UIMouseEventParameter e) { e.Use(); if ((e.buttons & UIMouseButton.Left) != 0) { _held = which; Slide(); } };
            Explain(s.Area, Text.SliderHelp);
            return s;
        }

        /// <summary>Every frame while the button is held, because the mouse can leave the slider.</summary>
        private void Slide()
        {
            Camera camera = _root.GetUIView().uiCamera;
            Vector3[] corners = _sliders[_held].Area.GetCorners();
            float left = float.MaxValue, right = float.MinValue;
            foreach (Vector3 corner in corners) { float x = camera.WorldToScreenPoint(corner).x; left = Mathf.Min(left, x); right = Mathf.Max(right, x); }
            float at = Mathf.Clamp01((Input.mousePosition.x - left) / (right - left));
            // A full turn is the same red again.
            if (_held == 0) _h = Mathf.Min(at, 0.9999f); else if (_held == 1) _s = at; else _v = at;
            int c = Shade.FromHue(_h, _s, _v);
            // The sliders are where the player has put them. A color alone would move them a little.
            _shown = c;
            if (c != _controller.Color) _controller.Change(c); else Refresh();
        }

        private void EndSlide()
        {
            if (_held < 0) return;
            _held = -1;
            _controller.EndChange();
        }

        public void Tick()
        {
            if (!_root.isVisible) return;
            UiKit.Settle(_root);
            if (_held < 0) return;
            if (Input.GetMouseButton(0)) Slide(); else EndSlide();
        }

        public void Refresh()
        {
            int c = _controller.Color;
            bool on = Colors.On;
            for (int i = 0; i < Modes.Length; i++)
            {
                UiKit.Choose(_modes[i], _controller.Mode == Modes[i]);
                UiKit.Ink(_modes[i], UiKit.Light);
                _modes[i].isEnabled = on || Modes[i] == Mode.Pick || Modes[i] == Mode.Move;
            }
            Fit(_controller.Mode == Mode.Move);
            if (_more.isVisible) RefreshMore();
            if (c >= 0 && c != _shown) Shade.ToHue(c, ref _h, ref _s, out _v);
            _shown = c;
            UiKit.Paint(_color, c < 0 ? UiKit.Chosen : Colors.To(c));
            if (!_code.hasFocus) _code.text = c < 0 ? "" : Shade.Write(c);
            UiKit.Choose(_own, c < 0);
            UiKit.Ink(_own, UiKit.Light);
            _own.isEnabled = _code.isEnabled = _copyColor.isEnabled = on;
            _pasteColor.isEnabled = on && _controller.Copied >= 0;
            float[] at = { _h, _s, _v };
            for (int i = 0; i < 3; i++) Draw(i, at[i], on);
            for (int i = 0; i < _recent.Length; i++)
            {
                UIButton b = _recent[i];
                b.isVisible = i < _controller.Settings.Recent.Count;
                if (b.isVisible) b.color = b.hoveredColor = b.pressedColor = b.focusedColor = b.disabledColor = Colors.To(_controller.Settings.Recent[i]);
                b.isEnabled = on;
            }
            _undo.isEnabled = Colors.Steps.Last != null;
            ShowHelp();
        }

        private void Draw(int which, float at, bool on)
        {
            Slider s = _sliders[which];
            Color32[] colors = new Color32[Slider.Steps];
            for (int i = 0; i < colors.Length; i++)
            {
                float x = i / (Slider.Steps - 1f);
                colors[i] = Colors.To(which == 0 ? Shade.FromHue(Mathf.Min(x, 0.9999f), 1f, 1f) : which == 1 ? Shade.FromHue(_h, x, _v) : Shade.FromHue(_h, _s, x));
            }
            s.Colors.SetPixels32(colors);
            s.Colors.Apply(false);
            s.Area.isEnabled = on;
            s.Area.opacity = on ? 1f : 0.4f;
            _kit.Put(s.Knob, at * (Inner - 16), 1, 16, 16);
        }

        private void Explain(UIComponent c, string text)
        {
            c.eventMouseEnter += delegate { _pointed = text; ShowHelp(); };
            c.eventMouseLeave += delegate { _pointed = null; ShowHelp(); };
        }

        private void ShowHelp()
        {
            int n = _controller.Selected.Count, all = _controller.Selection.Count;
            string rest = n > 0 ? string.Format(Text.Selected, Text.Count(n, Text.OneProp, Text.ManyProps)) : Text.NoneSelected;
            Mode m = _controller.Mode;
            string mode = m == Mode.Move ? _controller.Asks ?? (_controller.Carrying ? Text.Carrying : all == 0 ? Text.MoveHelp : Text.Count(all, Text.OneThing, Text.ManyThings) + ". " + Text.MoveMore) : m == Mode.Pick ? Text.PickHelp : m == Mode.Tint ? (n > 0 ? string.Format(Text.TintMore, Text.Count(n, Text.OneProp, Text.ManyProps)) : Text.TintHelp) : m == Mode.Paint ? (n > 0 ? Text.PaintedHelp : Text.PaintHelp) : null;
            string problem = _controller.Message ?? (_controller.Restart ? Text.Restart : mode == null ? Colors.Problem : null), text = _pointed ?? problem ?? mode ?? rest;
            // The player is looking at the color, and wonders why nothing happens.
            if (_controller.Dull && (_pointed == null || _pointed == Text.SliderHelp || _pointed == Text.CodeHelp || _pointed == Text.RecentHelp)) text = problem = Text.NoPart;
            _help.text = _kit.FitBox(text, HelpSize, Inner - 80, HelpHigh);
            _help.textColor = text == problem ? UiKit.Accent : UiKit.Soft;
        }

        private void Place(bool moved)
        {
            Settings s = _controller.Settings;
            Vector2 screen = UIView.GetAView().GetScreenResolution(), at = moved || s.HasPosition ? new Vector2(s.WindowX, s.WindowY) : new Vector2(screen.x - Width - 440, 64);
            _kit.Move(_root, at, screen);
        }

        private void OnKey(UIComponent c, UIKeyEventParameter e)
        {
            if (e.keycode != KeyCode.Escape || !_root.isVisible) return;
            e.Use();
            if (e.source is UITextField) { _shown = -2; _root.Focus(); Refresh(); }
            else if (_controller.Between) _controller.Safely(_controller.Undo);
            else if (_controller.Mode != Mode.None) _controller.Safely(delegate { _controller.Use(Mode.None); });
            else _controller.Safely(_controller.ToggleWindow);
        }
    }
}
