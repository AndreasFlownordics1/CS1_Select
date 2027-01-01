using System;
using System.Collections.Generic;
using ColossalFramework.UI;
using UnityEngine;

namespace CS1Select
{
    /// <summary>
    /// Colors, shapes and small builders for the window. Places and sizes are given in units of 1/1080 of the screen height, like the
    /// game's own interface, but drawn in whole screen pixels. That keeps text and lines sharp on large screens.
    /// </summary>
    public class UiKit
    {
        // The same look as CS1_Visuals. The game keeps few steps of dark colors, so red, green and blue must be equal there or they drift
        // apart. The accent marks only what the player has chosen.
        public static readonly Color32 Ground = Grey(29), Raise = Grey(46), Chosen = Grey(64), Line = Grey(70), Faint = Grey(116), Soft = Grey(170);
        public static readonly Color32 Light = new Color32(237, 235, 231, 255);
        public static readonly Color32 Accent = new Color32(217, 183, 124, 255);

        public const string Box = "box", Thin = "thin", Sheet = "sheet", Shadow = "shadow", Dot = "dot", Bar = "bar", Slim = "slim";
        public const string Pill = "pill", Close = "close", Check = "check", Back = "back", Before = "before", Next = "next", Logo = "logo";
        public const float IconSize = 24, ShadowSize = 26, PillWidth = 34, PillHeight = 18, SlimWidth = 4;
        /// <summary>The game places text this many screen pixels too high to look centered, on every screen.</summary>
        public const int TextDrop = 2;

        public readonly UITextureAtlas Atlas;
        /// <summary>Screen pixels for each unit.</summary>
        public readonly float Scale;
        private readonly float _screen;
        private static UIView _view;
        private readonly UIFont _regular, _bold;
        private readonly List<UnityEngine.Object> _owned = new List<UnityEngine.Object>();
        private readonly List<Drawing> _drawings = new List<Drawing>();
        private readonly string[] _only;

        private static Color32 Grey(byte v) { return new Color32(v, v, v, 255); }

        /// <summary>How much of a pixel a shape covers, from 0 to 1. y grows downwards.</summary>
        private delegate float Cover(float x, float y);

        private class Drawing
        {
            public string Name;
            public int Wide, High, Border;
            public Cover Cover;
        }

        /// <param name="size">1 for the size of the game's own interface.</param>
        /// <param name="only">The names of the pictures that are needed. None for all of them.</param>
        public UiKit(float size, params string[] only)
        {
            _only = only;
            UIView view = UIView.GetAView();
            _screen = ScreenScale;
            Scale = _screen * size;
            _regular = Find("OpenSans-Regular", view.defaultFont);
            _bold = Find("OpenSans-Semibold", view.defaultFont);
            DrawShapes();
            Atlas = Pack(view.defaultAtlas.material);
        }

        /// <summary>True when the player has picked another resolution. Then everything has to be built again.</summary>
        public bool Outdated { get { return _screen != ScreenScale; } }

        /// <summary>Screen pixels for each unit of the game's own interface.</summary>
        public static float ScreenScale
        {
            get
            {
                // The game looks through a list for it, and this is asked for in every frame.
                if (_view == null) _view = UIView.GetAView();
                return Mathf.Clamp(_view.uiCamera.pixelHeight / (float)_view.fixedHeight, 0.5f, 4f);
            }
        }

        private static UIFont Find(string name, UIFont other)
        {
            foreach (UIFont f in Resources.FindObjectsOfTypeAll<UIFont>()) if (f.name == name && f.isValid) return f;
            return other;
        }

        public void Destroy()
        {
            foreach (UnityEngine.Object o in _owned) if (o != null) UnityEngine.Object.Destroy(o);
            _owned.Clear();
        }

        public T Own<T>(T o) where T : UnityEngine.Object { _owned.Add(o); return o; }

        // Shapes. All are white and get their color from the control.

        private void DrawShapes()
        {
            float round = 4f * Scale, thin = Mathf.Max(1f, Mathf.Round(Scale * 0.75f));
            int edge = Mathf.CeilToInt(round) + 1, all = 2 * edge + 2;
            Stretchy(Box, all, edge, delegate(float x, float y) { return Inside(Rounded(x, y, all, round)); });
            Stretchy(Thin, all, edge, delegate(float x, float y) { return Ring(Rounded(x, y, all, round), thin); });
            int sheet = Mathf.CeilToInt(7f * Scale) + 1, whole = 2 * sheet + 2;
            Stretchy(Sheet, whole, sheet, delegate(float x, float y) { return Inside(Rounded(x, y, whole, 7f * Scale)); });
            float soft = ShadowSize * Scale;
            int far = Mathf.CeilToInt(soft * 1.4f), wide = 2 * far + 2;
            Stretchy(Shadow, wide, far, delegate(float x, float y)
            {
                float near = Mathf.Clamp01(-Rounded(x, y, wide, soft * 1.2f) / soft);
                return near * near * (3f - 2f * near);
            });
            Add(Bar, 8, 8, 0, delegate { return 1f; });
            int dot = Mathf.CeilToInt(16f * Scale);
            Add(Dot, dot, dot, 0, delegate(float x, float y) { return Inside(Rounded(x, y, dot, dot / 2f)); });

            // A bar with round ends, for scrolling.
            int slim = Mathf.RoundToInt(SlimWidth * Scale);
            Add(Slim, slim, slim + 2, slim / 2, delegate(float x, float y) { return Inside(Round(x, y, slim / 2f, Mathf.Clamp(y, slim / 2f, slim / 2f + 2f), slim / 2f)); });

            // Icons, in lines on a grid of 24 by 24.
            Icon(Close, 7.5f, 7.5f, 16.5f, 16.5f, 16.5f, 7.5f, 7.5f, 16.5f);
            Icon(Check, 7f, 12.5f, 10.5f, 16f, 10.5f, 16f, 17.5f, 8.5f);
            Icon(Back, 18f, 12f, 6.5f, 12f, 6.5f, 12f, 11f, 7.5f, 6.5f, 12f, 11f, 16.5f);
            Icon(Before, 13.5f, 7.5f, 9, 12, 9, 12, 13.5f, 16.5f);
            Icon(Next, 10.5f, 7.5f, 15, 12, 15, 12, 10.5f, 16.5f);
            Icon(Logo, delegate(float x, float y) { return y < 11.5f ? 99f : Mathf.Abs(Round(x, y, 12f, 14f, 4.8f)); }, 12f, 5f, 7.6f, 12f, 12f, 5f, 16.4f, 12f);
            int length = Mathf.RoundToInt(PillWidth * Scale), high = Mathf.RoundToInt(PillHeight * Scale);
            Add(Pill, length, high, 0, delegate(float x, float y)
            {
                float r = high / 2f, dx = Mathf.Max(0f, Mathf.Abs(x - length / 2f) - length / 2f + r);
                return Inside(Mathf.Sqrt(dx * dx + (y - r) * (y - r)) - r);
            });
        }

        private void Stretchy(string name, int size, int border, Cover cover) { Add(name, size, size, border, cover); }

        private void Add(string name, int wide, int high, int border, Cover cover)
        {
            if (_only.Length > 0 && Array.IndexOf(_only, name) < 0) return;
            _drawings.Add(new Drawing { Name = name, Wide = wide, High = high, Border = border, Cover = cover });
        }

        private void Icon(string name, params float[] lines) { Icon(name, null, lines); }

        /// <param name="bend">Distance to a curved part, or null.</param>
        /// <param name="lines">Start x, start y, end x and end y of each line.</param>
        private void Icon(string name, Cover bend, params float[] lines)
        {
            int size = Mathf.RoundToInt(IconSize * Scale);
            Add(name, size, size, 0, delegate(float px, float py)
            {
                float x = px * IconSize / size, y = py * IconSize / size, near = bend == null ? 99f : bend(x, y);
                for (int i = 0; i < lines.Length; i += 4) near = Mathf.Min(near, ToLine(x, y, lines[i], lines[i + 1], lines[i + 2], lines[i + 3]));
                return Mathf.Clamp01((0.75f - near) * Scale + 0.5f);
            });
        }

        /// <summary>Distance to the edge of a square with round corners. Below 0 is inside.</summary>
        private static float Rounded(float x, float y, float size, float radius)
        {
            float dx = Mathf.Abs(x - size / 2f) - size / 2f + radius, dy = Mathf.Abs(y - size / 2f) - size / 2f + radius;
            float ax = Mathf.Max(dx, 0f), ay = Mathf.Max(dy, 0f);
            return Mathf.Sqrt(ax * ax + ay * ay) + Mathf.Min(Mathf.Max(dx, dy), 0f) - radius;
        }

        /// <summary>Distance to the edge of a circle.</summary>
        private static float Round(float x, float y, float cx, float cy, float radius) { return Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy)) - radius; }

        private static float Inside(float distance) { return Mathf.Clamp01(0.5f - distance); }

        private static float Ring(float distance, float width) { return Inside(distance) - Inside(distance + width); }

        private static float ToLine(float x, float y, float ax, float ay, float bx, float by)
        {
            float dx = bx - ax, dy = by - ay, t = Mathf.Clamp01(((x - ax) * dx + (y - ay) * dy) / (dx * dx + dy * dy));
            dx = x - ax - t * dx; dy = y - ay - t * dy;
            return Mathf.Sqrt(dx * dx + dy * dy);
        }

        /// <summary>Puts all drawings side by side in one texture.</summary>
        private UITextureAtlas Pack(Material like)
        {
            const int gap = 2;
            int wide = gap, high = 0;
            foreach (Drawing d in _drawings) { wide += d.Wide + gap; high = Mathf.Max(high, d.High); }
            Color32[] pixels = new Color32[wide * high];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = new Color32(255, 255, 255, 0);
            Texture2D t = Own(new Texture2D(wide, high, TextureFormat.ARGB32, false));
            t.filterMode = FilterMode.Bilinear;
            t.wrapMode = TextureWrapMode.Clamp;
            UITextureAtlas atlas = Own(ScriptableObject.CreateInstance<UITextureAtlas>());
            atlas.name = "CS1_Select";
            Material m = Own(new Material(like));
            m.mainTexture = t;
            atlas.material = m;
            int left = gap;
            foreach (Drawing d in _drawings)
            {
                for (int y = 0; y < d.High; y++)
                    for (int x = 0; x < d.Wide; x++)
                        pixels[(d.High - 1 - y) * wide + left + x] = new Color32(255, 255, 255, (byte)(d.Cover(x + 0.5f, y + 0.5f) * 255f + 0.5f));
                // The plain bar is stretched a lot, so its edges must not touch the empty pixels next to it.
                float inset = d.Name == Bar ? 2f : 0f;
                Rect place = new Rect((left + inset) / wide, inset / high, (d.Wide - 2f * inset) / wide, (d.High - 2f * inset) / high);
                atlas.AddSprite(new UITextureAtlas.SpriteInfo { name = d.Name, texture = t, region = place, border = new RectOffset(d.Border, d.Border, d.Border, d.Border) });
                left += d.Wide + gap;
            }
            t.SetPixels32(pixels);
            t.Apply(false);
            _drawings.Clear();
            return atlas;
        }

        // Builders

        /// <summary>A part of the interface with nothing around it. Everything inside is drawn in screen pixels.</summary>
        public T Root<T>(string name, float w, float h) where T : UIComponent
        {
            T c = UIView.GetAView().AddUIComponent(typeof(T)) as T;
            c.name = name;
            c.transform.localScale = new Vector3(1f / _screen, 1f / _screen, 1f);
            c.size = new Vector2(Mathf.Round(w * Scale), Mathf.Round(h * Scale));
            return c;
        }

        public static T Add<T>(UIComponent parent) where T : UIComponent
        {
            T c = parent.AddUIComponent<T>();
            // Unity lets a new part keep its size on the screen, so it has to be told to follow the scale of the root.
            c.transform.localScale = Vector3.one;
            return c;
        }

        /// <summary>Places a part inside another. Both edges are rounded, so neighbours never leave a gap.</summary>
        public void Put(UIComponent c, float x, float y, float w, float h)
        {
            float left = Mathf.Round(x * Scale), top = Mathf.Round(y * Scale);
            c.size = new Vector2(Mathf.Round((x + w) * Scale) - left, Mathf.Round((y + h) * Scale) - top);
            c.relativePosition = new Vector3(left, top);
        }

        /// <summary>Moves something with nothing around it, but never out of the screen.</summary>
        public void Move(UIComponent root, Vector2 at, Vector2 screen)
        {
            float x = Mathf.Clamp(at.x, 0, Mathf.Max(0, screen.x - root.width / _screen)), y = Mathf.Clamp(at.y, 0, Mathf.Max(0, screen.y - root.height / _screen));
            root.relativePosition = new Vector3(x, y);
            Settle(root);
        }

        /// <summary>
        /// Moves something with nothing around it to the nearest whole pixel, or every line in it would be blurred. When the game runs in a
        /// window, its interface is often a little wider than the screen, and then the edge that places are counted from is between two pixels.
        /// So this is measured on the screen. It is done again in every frame, because the game puts everything back on its own units when the
        /// screen gets another size.
        /// </summary>
        public static void Settle(UIComponent root)
        {
            if (_view == null) _view = UIView.GetAView();
            Camera camera = _view.uiCamera;
            Vector3 now = camera.WorldToScreenPoint(root.GetCorners()[0]), to = new Vector3(Mathf.Round(now.x), Mathf.Round(now.y), now.z);
            if (Mathf.Abs(to.x - now.x) + Mathf.Abs(to.y - now.y) < 0.02f) return;
            root.transform.position += camera.ScreenToWorldPoint(to) - camera.ScreenToWorldPoint(now);
        }

        public UIPanel Area(UIComponent parent, float x, float y, float w, float h)
        {
            UIPanel p = Add<UIPanel>(parent);
            Put(p, x, y, w, h);
            return p;
        }

        public UISlicedSprite Shape(UIComponent parent, string sprite, Color32 color, float x, float y, float w, float h)
        {
            UISlicedSprite s = Add<UISlicedSprite>(parent);
            s.atlas = Atlas;
            // Before the size, because a sprite with borders cannot be smaller than them.
            s.spriteName = sprite;
            Paint(s, color);
            s.isInteractive = false;
            Put(s, x, y, w, h);
            return s;
        }

        /// <summary>A picture that is made while the game runs.</summary>
        public UITextureSprite Picture(UIComponent parent, Texture texture, float x, float y, float w, float h)
        {
            UITextureSprite s = Add<UITextureSprite>(parent);
            s.texture = texture;
            s.isInteractive = false;
            Put(s, x, y, w, h);
            return s;
        }

        /// <summary>What is turned off keeps its colors and is only dimmed. The game would draw it white.</summary>
        public static void Paint(UIComponent c, Color32 color) { c.color = c.disabledColor = color; }

        /// <summary>A line one screen pixel wide, or two on the largest screens.</summary>
        public UISlicedSprite Rule(UIComponent parent, float x, float y, float w)
        {
            UISlicedSprite s = Shape(parent, Bar, Line, x, y, w, 1f);
            s.height = Mathf.Max(1f, Mathf.Round(Scale * 0.6f));
            return s;
        }

        /// <param name="size">Height of the letters' line in units, 16 for the game's normal text.</param>
        public UILabel Label(UIComponent parent, string text, float size, bool bold, Color32 color, float x, float y, float w, float h, UIHorizontalAlignment align)
        {
            UILabel l = Add<UILabel>(parent);
            l.autoSize = false;
            l.font = bold ? _bold : _regular;
            // More than one line fits only in a tall label.
            bool lines = h > 2f * size;
            l.textScale = lines ? ForLines(size) : Letters(size);
            l.wordWrap = lines;
            l.textColor = color;
            l.textAlignment = align;
            l.verticalAlignment = lines ? UIVerticalAlignment.Top : UIVerticalAlignment.Middle;
            l.text = text;
            l.isInteractive = false;
            PutText(l, x, y, w, h);
            return l;
        }

        /// <summary>Gives a label another place or size.</summary>
        public void PutText(UILabel l, float x, float y, float w, float h)
        {
            Put(l, x, y, w, h);
            l.relativePosition += new Vector3(0, TextDrop);
        }

        /// <summary>How the game is told the size of a text. It rounds the letters up to whole pixels, and in a small window that is so much that a line would not have room.</summary>
        private float Letters(float size) { return (Scale < 1f ? Mathf.Round(size * Scale) : size * Scale) / 16f; }

        /// <summary>How the game is told the size of a text over several lines. Every line starts on a whole screen pixel, or some of them would be blurred.</summary>
        private float ForLines(float size)
        {
            float scale = Letters(size);
            UIDynamicFont font = _regular as UIDynamicFont;
            return font == null || font.baseline * scale < 1f ? scale : Mathf.Floor(font.baseline * scale + 0.01f) / font.baseline;
        }

        /// <summary>How wide a line of text is, in units.</summary>
        public float Measure(string text, float size, bool bold)
        {
            using (UIFontRenderer r = (bold ? _bold : _regular).ObtainRenderer())
            {
                r.maxSize = new Vector2(4096, 4096);
                r.pixelRatio = 1f;
                r.textScale = Letters(size);
                return r.MeasureString(text).x / Scale;
            }
        }

        /// <summary>How high a text is when it is broken over several lines, in units.</summary>
        public float MeasureHigh(string text, float size, float w)
        {
            // A renderer remembers the lines of the first text it has measured, so each text needs its own.
            using (UIFontRenderer r = _regular.ObtainRenderer())
            {
                r.maxSize = new Vector2(Mathf.Round(w * Scale), 4096);
                r.wordWrap = true;
                r.multiLine = true;
                r.pixelRatio = 1f;
                r.textScale = ForLines(size);
                return r.MeasureString(text).y / Scale;
            }
        }

        /// <summary>Breaks a text into lines that are no wider than this, where it has spaces.</summary>
        public List<string> Break(string text, float size, float width)
        {
            List<string> lines = new List<string>();
            string line = "";
            foreach (string word in text.Split(' '))
            {
                string longer = line.Length == 0 ? word : line + " " + word;
                if (line.Length > 0 && Measure(longer, size, false) > width) { lines.Add(line); line = word; }
                else line = longer;
            }
            lines.Add(line);
            return lines;
        }

        /// <summary>Shortens a text that is too wide, such as the name of something from the Workshop.</summary>
        public string Fit(string text, float size, bool bold, float width) { return Fit(text, delegate(string t) { return Measure(t, size, bold) <= width; }); }

        /// <summary>Shortens a text that needs more lines than there is room for.</summary>
        public string FitBox(string text, float size, float w, float h) { return Fit(text, delegate(string t) { return MeasureHigh(t, size, w) <= h; }); }

        private static string Fit(string text, Predicate<string> fits)
        {
            // Something as long as this never fits, and it would take long to measure.
            if (text.Length > 400) text = text.Substring(0, 400) + " ";
            if (fits(text)) return text;
            int good = 0, tooLong = text.Length;
            while (tooLong - good > 1)
            {
                int middle = (good + tooLong) / 2;
                if (fits(Shorten(text, middle))) good = middle; else tooLong = middle;
            }
            return Shorten(text, good);
        }

        private static string Shorten(string text, int length) { return text.Substring(0, length).TrimEnd(' ', ',') + "..."; }

        /// <summary>A button with text and no background until it is pointed at.</summary>
        public UIButton Button(UIComponent parent, string text, float size, float x, float y, float w, float h, Action click)
        {
            UIButton b = Add<UIButton>(parent);
            Style(b, text, size);
            Put(b, x, y, w, h);
            OnClick(b, click);
            Choose(b, false);
            return b;
        }

        /// <summary>A button with a thin frame, for what the player can do.</summary>
        public UIButton Framed(UIComponent parent, string text, float size, float x, float y, float w, float h, Action click)
        {
            UIButton b = Button(parent, text, size, x, y, w, h, click);
            Shape(b, Thin, Line, 0, 0, w, h);
            Ink(b, Light);
            return b;
        }

        /// <summary>Gives a button a dark background, so it can be seen on something that is chosen.</summary>
        public static void Fill(UIButton b)
        {
            b.normalBgSprite = b.focusedBgSprite = b.disabledBgSprite = Box;
            b.color = b.focusedColor = b.disabledColor = Ground;
        }

        /// <summary>Gives a button with a frame another place or size.</summary>
        public void PutFramed(UIButton b, float x, float y, float w, float h)
        {
            Put(b, x, y, w, h);
            foreach (UIComponent frame in b.components) Put(frame, 0, 0, w, h);
        }

        /// <summary>A field for a short text.</summary>
        /// <param name="hint">What to write in it. It is shown while the field is empty.</param>
        /// <param name="longest">How many letters there is room for.</param>
        /// <param name="enter">Called with the text when the player presses Enter.</param>
        public UITextField Field(UIComponent parent, string hint, float size, float x, float y, float w, float h, int longest, Action<string> enter)
        {
            UISlicedSprite frame = Shape(parent, Thin, Line, x, y, w, h);
            UITextField f = Add<UITextField>(parent);
            f.atlas = Atlas;
            f.font = _regular;
            f.textScale = Letters(size);
            f.textColor = Light;
            f.disabledTextColor = Faint;
            f.normalBgSprite = f.hoveredBgSprite = f.focusedBgSprite = f.disabledBgSprite = "";
            f.horizontalAlignment = UIHorizontalAlignment.Left;
            f.builtinKeyNavigation = true;
            f.isInteractive = true;
            f.readOnly = false;
            f.submitOnFocusLost = false;
            f.numericalOnly = false;
            f.allowFloats = f.allowNegative = false;
            f.selectOnFocus = true;
            f.selectionSprite = Bar;
            f.selectionBackgroundColor = new Color32(217, 183, 124, 90);
            f.cursorWidth = Mathf.Max(1, Mathf.RoundToInt(Scale));
            f.cursorBlinkTime = 0.45f;
            f.maxLength = longest;
            Put(f, x, y, w, h);
            // The game writes from the top of the field, and has no way to center the text.
            int above = Mathf.RoundToInt((h - size * 1.36f) / 2f * Scale);
            f.padding = new RectOffset(Mathf.RoundToInt(8f * Scale), Mathf.RoundToInt(6f * Scale), above + 2 * TextDrop, Mathf.Max(0, above - 2 * TextDrop));
            UILabel empty = Label(parent, hint, size, false, Faint, x + 8, y + h / 2 - size, w - 14, 2 * size, UIHorizontalAlignment.Left);
            f.eventEnterFocus += delegate { frame.color = Accent; empty.isVisible = false; };
            f.eventLeaveFocus += delegate { frame.color = Line; empty.isVisible = f.text.Length == 0; };
            f.eventTextChanged += delegate { empty.isVisible = f.text.Length == 0 && !f.hasFocus; };
            f.eventTextSubmitted += delegate(UIComponent c, string text) { enter(text); };
            return f;
        }

        public void Style(UIButton b, string text, float size)
        {
            b.atlas = Atlas;
            b.font = _regular;
            b.text = text;
            b.textScale = Letters(size);
            b.textHorizontalAlignment = UIHorizontalAlignment.Center;
            b.textVerticalAlignment = UIVerticalAlignment.Middle;
            Inset(b, 0, 0);
        }

        /// <summary>Keeps the text of a button away from its sides.</summary>
        public void Inset(UIButton b, float left, float right)
        {
            // Half of the space above moves centered text down.
            b.textPadding = new RectOffset(Mathf.RoundToInt(left * Scale), Mathf.RoundToInt(right * Scale), 2 * TextDrop, 0);
        }

        public UIButton IconButton(UIComponent parent, string icon, float x, float y, Action click)
        {
            UIButton b = Button(parent, "", 12, x, y, IconSize, IconSize, click);
            ShowIcon(b, icon);
            Tint(b, Soft);
            return b;
        }

        public static void ShowIcon(UIButton b, string icon)
        {
            b.normalBgSprite = b.hoveredBgSprite = b.pressedBgSprite = b.focusedBgSprite = b.disabledBgSprite = "";
            b.normalFgSprite = b.hoveredFgSprite = b.pressedFgSprite = b.focusedFgSprite = b.disabledFgSprite = icon;
            b.foregroundSpriteMode = UIForegroundSpriteMode.Stretch;
        }

        public static void Tint(UIButton b, Color32 rest)
        {
            b.color = b.focusedColor = b.disabledColor = rest;
            b.hoveredColor = b.pressedColor = Light;
        }

        public static void OnClick(UIComponent c, Action click)
        {
            if (click == null) return;
            MouseEventHandler handler = delegate(UIComponent x, UIMouseEventParameter e) { e.Use(); click(); };
            c.eventClick += handler;
            // The game reports a quick second click only as a double click.
            c.eventDoubleClick += handler;
        }

        /// <summary>One of several choices. Quiet until it is chosen or pointed at.</summary>
        public static void Choose(UIButton b, bool chosen)
        {
            b.normalBgSprite = b.focusedBgSprite = chosen ? Box : "";
            b.hoveredBgSprite = b.pressedBgSprite = Box;
            b.disabledBgSprite = "";
            b.color = b.focusedColor = b.disabledColor = Chosen;
            b.hoveredColor = b.pressedColor = chosen ? Chosen : Raise;
            Ink(b, chosen ? Light : Soft);
            b.disabledTextColor = b.textColor;
        }

        public static void Ink(UIButton b, Color32 rest)
        {
            b.textColor = b.focusedTextColor = rest;
            b.hoveredTextColor = b.pressedTextColor = Light;
            b.disabledTextColor = Faint;
        }
    }
}
