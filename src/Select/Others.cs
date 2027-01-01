using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using ColossalFramework.Plugins;

namespace CS1Select
{
    /// <summary>
    /// Mods that keep something of their own about roads, houses and props: traffic rules, road markings and so on. They have a small file called
    /// MoveItIntegration for being asked about it. Every mod brings its own copy of that file, so it is not certain which one is used. Here they are
    /// found by name, and nothing in this mod depends on any of the copies.
    /// </summary>
    public static class Others
    {
        private delegate object Asks(InstanceID id);
        private delegate void Gives(InstanceID id, object answer, Dictionary<InstanceID, InstanceID> map);

        private delegate void Turns(InstanceID id, object answer, Dictionary<InstanceID, InstanceID> map, float turned, float mirror);

        private delegate string Writes(object answer);
        private delegate object Reads(string text, Version version);

        private class One { public string Name; public string Version; public Writes Write; public Reads Read; public Asks Copy; public Gives Paste, Flip; public Turns Mirror; public bool Failed; }

        private static readonly List<One> All = new List<One>();

        public static int Count { get { return All.Count; } }

        /// <summary>When a city opens. Move It only looks once, so there a mod that is turned on later is not seen before a restart.</summary>
        public static void Find()
        {
            All.Clear();
            string names = "";
            foreach (PluginManager.PluginInfo p in PluginManager.instance.GetPluginsInfo())
            {
                if (!p.isEnabled) continue;
                foreach (Assembly a in p.GetAssemblies())
                    foreach (Type t in TypesIn(a)) try { Add(t); }
                    catch (Exception e) { Mod.Log("The settings of a mod cannot be copied: " + t.FullName + ". " + e.Message); }
            }
            foreach (One o in All) names += (names == "" ? "" : ", ") + o.Name;
            if (All.Count > 0) Mod.Log("Asked when something is copied or deleted: " + names + ".");
            Skins.Find();
        }

        private static Type[] TypesIn(Assembly a)
        {
            try { return a.GetTypes(); }
            // A mod can have parts that need another mod. The rest of it still counts.
            catch (ReflectionTypeLoadException e) { return Array.FindAll(e.Types, delegate(Type t) { return t != null; }); }
            catch (Exception) { return Type.EmptyTypes; }
        }

        public static void Add(Type factory)
        {
            if (!factory.IsClass || factory.IsAbstract) return;
            Type asked = factory.GetInterface("MoveItIntegration.IMoveItIntegrationFactory");
            if (asked == null) return;
            object mod = asked.GetMethod("GetInstance").Invoke(Activator.CreateInstance(factory), null);
            Type t = mod.GetType();
            string name = (string)t.GetProperty("ID").GetValue(mod, null);
            // This mod's own colors, for the real Move It. Here they go along by themselves.
            if (name == "CS1_Select.Colors") return;
            // The file has two versions of Mirror, with the angles and without, and TM:PE has the old one. Which file the game has kept is
            // up to chance, so it is the mod's own method that counts. Move It asks for the new one, and when that is missing the copy loses all
            // that the mods know.
            Type[] old = { typeof(InstanceID), typeof(object), typeof(Dictionary<InstanceID, InstanceID>) };
            MethodInfo mirror = Own(t.GetMethod("Mirror", new Type[] { old[0], old[1], old[2], typeof(float), typeof(float) })), flip = Own(t.GetMethod("Mirror", old));
            All.Add(new One
            {
                Name = name,
                Version = t.GetProperty("DataVersion").GetValue(mod, null).ToString(),
                Write = (Writes)Delegate.CreateDelegate(typeof(Writes), mod, t.GetMethod("Encode64", new Type[] { typeof(object) })),
                Read = (Reads)Delegate.CreateDelegate(typeof(Reads), mod, t.GetMethod("Decode64", new Type[] { typeof(string), typeof(Version) })),
                Mirror = mirror == null ? null : (Turns)Delegate.CreateDelegate(typeof(Turns), mod, mirror),
                Flip = flip == null ? null : (Gives)Delegate.CreateDelegate(typeof(Gives), mod, flip),
                Copy = (Asks)Delegate.CreateDelegate(typeof(Asks), mod, t.GetMethod("Copy", new Type[] { typeof(InstanceID) })),
                Paste = (Gives)Delegate.CreateDelegate(typeof(Gives), mod, t.GetMethod("Paste", new Type[] { typeof(InstanceID), typeof(object), typeof(Dictionary<InstanceID, InstanceID>) }))
            });
        }

        /// <summary>Null for the one that comes with the file. It only calls Paste.</summary>
        private static MethodInfo Own(MethodInfo m) { return m == null || m.DeclaringType.FullName == "MoveItIntegration.MoveItIntegrationBase" ? null : m; }

        /// <summary>What they know about something, or null. In the thread that draws, as Move It does it.</summary>
        public static object[] Ask(InstanceID id)
        {
            object[] answers = null;
            for (int i = 0; i < All.Count; i++)
            {
                object answer = null;
                try { answer = All[i].Copy(id); }
                catch (Exception e) { Blame(All[i], id, e); }
                if (answer == null) continue;
                if (answers == null) answers = new object[All.Count];
                answers[i] = answer;
            }
            return answers;
        }

        /// <summary>Gives it to the new one. In the simulation, as Move It does it.</summary>
        /// <param name="map">From old numbers to new, also of the lanes.</param>
        public static void Give(InstanceID id, object[] answers, Dictionary<InstanceID, InstanceID> map)
        {
            for (int i = 0; i < answers.Length && i < All.Count; i++)
            {
                if (answers[i] == null) continue;
                try { All[i].Paste(id, answers[i], map); }
                catch (Exception e) { Blame(All[i], id, e); }
            }
        }

        /// <summary>Gives it to one that is mirrored.</summary>
        /// <param name="angle">The way the first one faces. Roads and nodes have none.</param>
        /// <param name="line">The way the line of the mirror goes.</param>
        public static void Mirror(InstanceID id, object[] answers, Dictionary<InstanceID, InstanceID> map, float angle, float line)
        {
            // The line is counted from north in Move It, and from east here.
            float mirror = line - (float)(Math.PI / 2), turned = (float)((2.0 * (mirror - angle)) % (Math.PI * 2));
            for (int i = 0; i < answers.Length && i < All.Count; i++)
            {
                if (answers[i] == null) continue;
                try
                {
                    if (All[i].Mirror != null) All[i].Mirror(id, answers[i], map, turned, mirror);
                    else if (All[i].Flip != null) All[i].Flip(id, answers[i], map);
                    else All[i].Paste(id, answers[i], map);
                }
                catch (Exception e) { Blame(All[i], id, e); }
            }
        }

        // For files. In the thread that draws, as in Move It.

        /// <summary>Lets the mods write their answers. Some of them have no way to do it, and give nothing.</summary>
        public static void Write(InstanceID id, object[] answers, List<SavedNote> to)
        {
            for (int i = 0; i < answers.Length && i < All.Count; i++)
            {
                if (answers[i] == null) continue;
                try
                {
                    string text = All[i].Write(answers[i]);
                    if (!string.IsNullOrEmpty(text)) to.Add(new SavedNote { Mod = All[i].Name, Version = All[i].Version, Data = text });
                }
                catch (Exception e) { Blame(All[i], id, e); }
            }
        }

        /// <param name="ours">What this mod reads by itself.</param>
        /// <param name="unknown">Gets the mods that are not here.</param>
        /// <returns>The answers in the same order as from Ask, or null.</returns>
        public static object[] Read(InstanceID id, List<SavedNote> notes, string ours, ICollection<string> unknown)
        {
            object[] answers = null;
            foreach (SavedNote n in notes)
            {
                if (n.Mod == ours) continue;
                int i = All.FindIndex(delegate(One o) { return o.Name == n.Mod; });
                if (i < 0) { if (!unknown.Contains(n.Mod)) unknown.Add(n.Mod); continue; }
                try
                {
                    object answer = All[i].Read(n.Data, new Version(n.Version));
                    if (answer == null) continue;
                    if (answers == null) answers = new object[All.Count];
                    answers[i] = answer;
                }
                catch (Exception e) { Blame(All[i], id, e); }
            }
            return answers;
        }

        /// <summary>One line in the log for each mod. The rest of its errors are most likely the same.</summary>
        private static void Blame(One o, InstanceID id, Exception e)
        {
            if (!o.Failed) Mod.Log(o.Name + " could not copy its settings for " + id.Type + " " + id.Index + ". " + e);
            o.Failed = true;
        }
    }

    /// <summary>
    /// The looks a road has from Network Skins, which does not have the small file. Move It makes the look the one in the player's hand, and the next
    /// road that is built gets it too. Here only the copy does.
    /// </summary>
    public static class Skins
    {
        private const BindingFlags Any = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        /// <summary>A look by its parts. The mod throws the look itself away when the last road with it is gone.</summary>
        private class Look { public object Of, Parts; }

        private static object _manager;
        private static Type _skin;
        private static FieldInfo _segments, _nodes, _applied, _of, _parts;
        private static MethodInfo _match, _onSegment, _onNode, _write, _read;

        public static bool There { get { return _manager != null; } }

        public static void Find()
        {
            _manager = null;
            foreach (PluginManager.PluginInfo p in PluginManager.instance.GetPluginsInfo())
            {
                if (!p.isEnabled) continue;
                foreach (Assembly a in p.GetAssemblies())
                {
                    Type manager = a.GetType("NetworkSkins.Skins.NetworkSkinManager", false);
                    if (manager == null) continue;
                    try { Learn(manager, a.GetType("NetworkSkins.Skins.NetworkSkin", true)); }
                    catch (Exception e) { _manager = null; Mod.Log("The looks from Network Skins cannot be copied. " + e.Message); }
                    return;
                }
            }
        }

        private static void Learn(Type manager, Type skin)
        {
            _skin = skin;
            _segments = Need(manager.GetField("SegmentSkins", Any), "SegmentSkins");
            _nodes = Need(manager.GetField("NodeSkins", Any), "NodeSkins");
            _applied = Need(manager.GetField("AppliedSkins", Any), "AppliedSkins");
            _of = Need(skin.GetField("Prefab", Any), "Prefab");
            _parts = Need(skin.GetField("_modifiers", Any), "_modifiers");
            _match = Need(skin.GetMethod("GetMatchingSkinFromList", Any), "GetMatchingSkinFromList");
            _onSegment = Need(manager.GetMethod("PasteSegmentSkin", Any), "PasteSegmentSkin");
            _onNode = Need(manager.GetMethod("UpdateNodeSkin", Any), "UpdateNodeSkin");
            // Only for files. The rest works without.
            Type serializer = manager.Assembly.GetType("NetworkSkins.Skins.Serialization.ModifierDataSerializer", false);
            _write = serializer == null ? null : serializer.GetMethod("Serialize", Any, null, new Type[] { _parts.FieldType }, null);
            _read = serializer == null ? null : serializer.GetMethod("Deserialize", Any, null, new Type[] { typeof(byte[]) }, null);
            _manager = Need(manager.GetProperty("instance", Any), "instance").GetValue(null, null);
        }

        private static T Need<T>(T found, string name) where T : class
        {
            if (found == null) throw new MissingMemberException("This version has no " + name + ".");
            return found;
        }

        /// <summary>What a road or a node looks like, or null.</summary>
        public static object Of(InstanceID id)
        {
            if (_manager == null) return null;
            Array all = (id.Type == InstanceType.NetSegment ? _segments : _nodes).GetValue(null) as Array;
            int i = (int)id.Index;
            object skin = all == null || i >= all.Length ? null : all.GetValue(i);
            return skin == null ? null : new Look { Of = _of.GetValue(skin), Parts = _parts.GetValue(skin) };
        }

        /// <summary>A look for a file, written as Move It does it, or null.</summary>
        public static string Write(object look)
        {
            Look l = look as Look;
            if (_manager == null || _write == null || l == null) return null;
            try { return Convert.ToBase64String((byte[])_write.Invoke(null, new object[] { l.Parts })); }
            catch (Exception e) { Mod.Log("A look from Network Skins could not be saved. " + e); return null; }
        }

        public static object Read(string text, NetInfo of)
        {
            if (_manager == null || _read == null || text == null) return null;
            try
            {
                object parts = _read.Invoke(null, new object[] { Convert.FromBase64String(text) });
                return parts == null ? null : new Look { Of = of, Parts = parts };
            }
            catch (Exception e) { Mod.Log("A look from Network Skins could not be read. " + e.Message); return null; }
        }

        public static void Put(InstanceID id, object look)
        {
            Look l = look as Look;
            if (_manager == null || l == null) return;
            object skin = _match.Invoke(null, new object[] { _applied.GetValue(_manager), l.Of, l.Parts }) ?? Activator.CreateInstance(_skin, l.Of, l.Parts);
            if (id.Type == InstanceType.NetSegment) _onSegment.Invoke(_manager, new object[] { id.NetSegment, skin });
            else _onNode.Invoke(_manager, new object[] { id.NetNode, skin });
        }
    }
}
