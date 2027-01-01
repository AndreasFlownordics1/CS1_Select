using System;
using System.Collections.Generic;
using ColossalFramework;
using ColossalFramework.Math;
using ColossalFramework.Plugins;
using ICities;
using UnityEngine;

namespace CS1Select
{
    /// <summary>The colors of the props in this city: read from the city, given to the game when it draws, and saved again.</summary>
    public static class Colors
    {
        public static readonly Store Store = new Store(65536);
        public static readonly Steps Steps = new Steps();

        /// <summary>Why colors do not work here, or null.</summary>
        public static string Problem { get; private set; }
        /// <summary>False while another mod has the props or their colors, or when the saved colors could not be read.</summary>
        public static bool On { get; private set; }

        private static ISerializableData _city;
        private static bool _loaded;
        /// <summary>The colors came from Prop Painter and have not been compared with the assets yet.</summary>
        private static bool _fromOld;
        private static readonly Dictionary<uint, uint> _assets = new Dictionary<uint, uint>();

        public static void Connect(ISerializableData city) { _city = city; }

        public static void Close()
        {
            Show(0, Shade.None);
            Store.Clear(); Steps.Clear(); _assets.Clear();
            _loaded = _fromOld = On = false;
            Problem = null;
        }

        public static void Load()
        {
            Close();
            if (_city == null) return;
            _loaded = true;
            if (!Things.HasProps) { Problem = Text.PropsElsewhere; Mod.Log(Problem); return; }
            if (OldIsOn) { Problem = Text.OldIsOn; return; }
            try
            {
                byte[] ours = _city.LoadData(SavedColors.Key), old = _city.LoadData(SavedColors.OldKey);
                if (!SavedColors.IsOld(old)) old = null;
                SavedColors.Read read = ours == null ? null : SavedColors.Parse(ours);
                // When its list is not the one we left behind, Prop Painter has been in use since, and it knows best.
                if (old != null && (read == null || SavedColors.Sum(old) != read.OldSum))
                {
                    for (uint id = 1; id < Store.Room; id++) Store[id] = SavedColors.OldColor(old, id);
                    _fromOld = true;
                }
                else if (read != null) foreach (SavedColors.Entry e in read.Entries) { Store[e.Id] = e.Color; _assets[e.Id] = e.Asset; }
                On = true;
            }
            catch (Exception e) { Store.Clear(); Problem = Text.Damaged; Mod.Fail("The colors could not be read.", e); }
        }

        /// <summary>When everything in the city is there: forgets colors that belong to nobody.</summary>
        public static void Settle()
        {
            // The mod can be turned on while a city is open, and then the game does not ask for this.
            if (!_loaded) Load();
            if (!On) return;
            PropInstance[] props = PropManager.instance.m_props.m_buffer;
            int own = 0, gone = 0;
            for (uint id = 1; id < Store.Room && id < props.Length; id++)
            {
                int c = Store[id];
                if (c < 0) continue;
                uint asset;
                PropInfo info = props[id].m_flags == 0 ? null : props[id].Info;
                if (props[id].m_flags == 0) { Store[id] = Shade.None; gone++; }
                // Another prop has got the number while this mod was off.
                else if (info != null && _assets.TryGetValue(id, out asset) && asset != 0 && asset != SavedColors.Sum(info.name)) { Store[id] = Shade.None; gone++; }
                else if (_fromOld && info != null && c == Own(info, id)) { Store[id] = Shade.None; own++; }
            }
            Mod.Log("Ready. " + Store.Count + " props have a color of their own" + (_fromOld ? ", read from Prop Painter" : "") + ". Left out: " + own + " with the color of their asset, and " + gone + " for props that are gone.");
            _fromOld = false;
        }

        public static void Save()
        {
            if (_city == null || !_loaded || !On) return;
            try
            {
                byte[] old = _city.LoadData(SavedColors.OldKey);
                uint sum = 0;
                // Going back to Prop Painter must still be possible.
                if (SavedColors.IsOld(old))
                {
                    old = SavedColors.WriteOld(old, Store);
                    _city.SaveData(SavedColors.OldKey, old);
                    sum = SavedColors.Sum(old);
                }
                PropInstance[] props = PropManager.instance.m_props.m_buffer;
                _city.SaveData(SavedColors.Key, SavedColors.Write(Store, delegate(uint id)
                {
                    PropInfo info = id < props.Length ? props[id].Info : null;
                    uint asset;
                    if (info != null) return SavedColors.Sum(info.name);
                    // The asset is missing today, but it can come back.
                    return _assets.TryGetValue(id, out asset) ? asset : 0;
                }, sum));
            }
            catch (Exception e) { Mod.Fail("The colors could not be saved.", e); }
        }

        private static bool OldIsOn
        {
            get
            {
                foreach (PluginManager.PluginInfo p in PluginManager.instance.GetPluginsInfo())
                    if (p.isEnabled) foreach (System.Reflection.Assembly a in p.GetAssemblies()) if (a.GetName().Name == "PropPainter") return true;
                return false;
            }
        }

        public static void Blame(string problem) { if (Problem == null) Problem = problem; }

        // Colors

        public static int From(Color c) { Color32 b = c; return Shade.Of(b.r, b.g, b.b); }
        public static Color32 To(int c) { return new Color32((byte)Shade.Red(c), (byte)Shade.Green(c), (byte)Shade.Blue(c), 255); }

        /// <summary>The color a prop has by itself. The game throws the dice for the size first, and then for one of four colors.</summary>
        public static int Own(PropInfo info, uint id)
        {
            Randomizer dice = new Randomizer((ushort)id);
            dice.Int32(10000u);
            return From(info.GetColor(ref dice));
        }

        /// <summary>The color a prop has now, or none when it is not known.</summary>
        public static int Now(ushort id)
        {
            // Move It can have props in the hand that only another mod knows.
            if (!Things.HasProps) return Shade.None;
            int c = Store[id];
            PropInfo info = PropManager.instance.m_props.m_buffer[id].Info;
            return c >= 0 || info == null ? c : Own(info, id);
        }

        /// <summary>The game asks for this in place of the asset's own color.</summary>
        public static Color Draw(PropInfo info, ref Randomizer dice, ushort id)
        {
            Color own = info.GetColor(ref dice);
            int c = id == _shown ? _shownColor : Store[id];
            if (c < 0) return own;
            Color mine = To(c);
            mine.a = own.a;
            return mine;
        }

        private static volatile int _shown, _shownColor = Shade.None;

        /// <summary>One prop is drawn in this color without having it, because the player points at it with Paint. Number 0 is none.</summary>
        public static void Show(ushort id, int color) { _shownColor = color; _shown = id; }

        /// <summary>Some props are drawn many at a time, and the game has to make those again.</summary>
        public static void Redraw(uint[] ids)
        {
            uint[] these = (uint[])ids.Clone();
            SimulationManager.instance.AddAction(delegate
            {
                PropManager props = PropManager.instance;
                foreach (uint id in these) if (id < props.m_props.m_size && props.m_props.m_buffer[id].m_flags != 0) props.UpdatePropRenderer((ushort)id, true);
            });
        }

        // What new props get

        private static PropInfo _keepFor;
        private static int _keep = Shade.None;

        /// <summary>The next props of this kind that the player places get this color too.</summary>
        public static void Keep(PropInfo info, int color) { _keepFor = null; _keep = color; _keepFor = color < 0 ? null : info; }

        public static void Placed(ushort id)
        {
            PropInfo info = _keepFor;
            // Other mods can place other things while this one is in the hand.
            if ((object)info == null || !On || (object)PropManager.instance.m_props.m_buffer[id].Info != (object)info) return;
            PropTool tool = ToolsModifierControl.toolController == null ? null : ToolsModifierControl.toolController.CurrentTool as PropTool;
            if ((object)tool != null && (object)tool.m_prefab == (object)info) Store[id] = _keep;
        }

        /// <summary>The number of a prop that is deleted goes to a new one, and that must not get its color.</summary>
        public static void Released(ushort id)
        {
            Store[id] = Shade.None;
            Steps.Forget(id);
        }
    }
}
