using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using ColossalFramework.UI;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Bench
{
    /// <summary>
    /// Reads the game's own files (Unity 5.6, version 17) and makes its interface and its roads again in the editor. The fields of a
    /// script are stored in the order they have in the code, so the game's classes tell how to read them.
    /// </summary>
    public class GameFiles
    {
        private const int GameObjectId = 1, TransformId = 4, MaterialId = 21, TextureId = 28, ScriptId = 114, FontId = 128;
        /// <summary>What is read in full wherever something points to it. Everything else that is no part of the interface stays empty.</summary>
        private static readonly Type[] Assets = { typeof(UITextureAtlas), typeof(UIFont), typeof(ItemClass), typeof(BuildingInfoGen), typeof(VehicleInfoGen) };
        private const BindingFlags Own = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        private struct Entry { public int Class, Size, Type; public long At; }
        private struct Link { public int File; public long Id; }

        /// <summary>One of the game's files. Only the list of what is in it is kept in memory.</summary>
        private class Source
        {
            public string Name;
            public FileStream Data;
            public readonly List<int> Scripts = new List<int>();
            public readonly List<Link> ScriptLinks = new List<Link>();
            public readonly List<string> Others = new List<string>();
            public readonly Dictionary<long, Entry> Entries = new Dictionary<long, Entry>();
            public readonly Dictionary<long, Object> Made = new Dictionary<long, Object>();
        }

        private struct Unfilled { public Source File; public long Id; public Object Target; }

        private readonly string _folder;
        private readonly Assembly[] _code;
        private readonly Dictionary<string, Source> _sources = new Dictionary<string, Source>();
        private readonly Dictionary<string, Type> _types = new Dictionary<string, Type>();
        private readonly Dictionary<Type, List<FieldInfo>> _fields = new Dictionary<Type, List<FieldInfo>>();
        private readonly List<Unfilled> _unfilled = new List<Unfilled>();
        private readonly Func<string, Font> _fonts;

        /// <summary>Which scripts are made. The others are left out.</summary>
        public Predicate<Type> Wants = delegate { return true; };
        /// <summary>True for a part of the interface that is made without the parts inside it.</summary>
        public Predicate<string> Hollow = delegate { return false; };
        public readonly Dictionary<string, int> LeftOut = new Dictionary<string, int>();

        public GameFiles(string folder, Func<string, Font> fonts, params Assembly[] code)
        {
            _folder = folder;
            _fonts = fonts;
            _code = code;
        }

        // The files

        private class Reader
        {
            private readonly byte[] _d;
            public int At;
            private readonly bool _big;
            public Reader(byte[] data, bool big) { _d = data; _big = big; }
            public int Left { get { return _d.Length - At; } }
            public byte Byte() { return _d[At++]; }
            public bool Bool() { return _d[At++] != 0; }
            public short Short() { short v = BitConverter.ToInt16(_d, At); At += 2; return v; }
            public int Int()
            {
                int v = _big ? _d[At] << 24 | _d[At + 1] << 16 | _d[At + 2] << 8 | _d[At + 3] : BitConverter.ToInt32(_d, At);
                At += 4;
                return v;
            }
            public long Long() { long v = BitConverter.ToInt64(_d, At); At += 8; return v; }
            public float Float() { float v = BitConverter.ToSingle(_d, At); At += 4; return v; }
            public double Double() { double v = BitConverter.ToDouble(_d, At); At += 8; return v; }
            public void Align() { At = (At + 3) & ~3; }
            public byte[] Bytes(int n) { byte[] b = new byte[n]; Buffer.BlockCopy(_d, At, b, 0, n); At += n; return b; }
            public string Text() { int n = Int(); string s = Encoding.UTF8.GetString(_d, At, n); At += n; Align(); return s; }
            public string Name() { int from = At; while (_d[At] != 0) At++; string s = Encoding.UTF8.GetString(_d, from, At - from); At++; return s; }
            public Link Link() { Link l; l.File = Int(); l.Id = Long(); return l; }
        }

        private Source Open(string name)
        {
            Source s;
            if (_sources.TryGetValue(name, out s)) return s;
            string path = Path.Combine(_folder, name);
            if (!File.Exists(path)) return _sources[name] = null;
            s = new Source { Name = name, Data = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096) };
            Reader head = new Reader(Read(s, 0, 20), true);
            int size = head.Int();
            head.Int();
            if (head.Int() != 17) throw new IOException(name + " has another version.");
            long start = head.Int();
            Reader r = new Reader(Read(s, 20, size), false);
            r.Name();
            r.Int();
            r.Byte();
            List<int> classes = new List<int>();
            for (int n = r.Int(); n > 0; n--)
            {
                int id = r.Int();
                r.Byte();
                classes.Add(id);
                s.Scripts.Add(r.Short());
                r.At += id == ScriptId ? 32 : 16;
            }
            // Numbers are placed as they are in the file, which starts 20 bytes earlier.
            for (int n = r.Int(); n > 0; n--)
            {
                r.Align();
                long id = r.Long();
                Entry e;
                e.At = start + (uint)r.Int();
                e.Size = r.Int();
                e.Type = r.Int();
                e.Class = classes[e.Type];
                s.Entries[id] = e;
            }
            for (int n = r.Int(); n > 0; n--) { Link l; l.File = r.Int(); r.Align(); l.Id = r.Long(); s.ScriptLinks.Add(l); }
            for (int n = r.Int(); n > 0; n--) { r.Name(); r.At += 20; s.Others.Add(Path.GetFileName(r.Name())); }
            return _sources[name] = s;
        }

        private static byte[] Read(Source s, long at, int size)
        {
            byte[] b = new byte[size];
            s.Data.Position = at;
            for (int got = 0; got < size;)
            {
                int n = s.Data.Read(b, got, size - got);
                if (n == 0) throw new EndOfStreamException(s.Name);
                got += n;
            }
            return b;
        }

        private Reader Open(Source s, long id) { Entry e = s.Entries[id]; return new Reader(Read(s, e.At, e.Size), false); }

        private Source Follow(Source s, Link l) { return l.File == 0 ? s : Open(s.Others[l.File - 1]); }

        /// <summary>The class of a script in the files, or null when it is not in the code.</summary>
        private Type TypeOf(Source s, Link l)
        {
            Source g = Follow(s, l);
            if (g == null || !g.Entries.ContainsKey(l.Id)) return null;
            string key = g.Name + l.Id;
            Type t;
            if (_types.TryGetValue(key, out t)) return t;
            Reader r = Open(g, l.Id);
            r.Text(); r.Int(); r.At += 16;
            string name = r.Text(), space = r.Text();
            foreach (Assembly a in _code) if (t == null) t = a.GetType(space == "" ? name : space + "." + name);
            return _types[key] = t;
        }

        // Scripts

        /// <summary>The fields Unity stores, in the order of the file.</summary>
        private List<FieldInfo> Stored(Type t)
        {
            List<FieldInfo> all;
            if (_fields.TryGetValue(t, out all)) return all;
            all = new List<FieldInfo>();
            List<Type> line = new List<Type>();
            for (Type b = t; b != null && b.Assembly != typeof(object).Assembly && b.Assembly != typeof(Object).Assembly; b = b.BaseType) line.Insert(0, b);
            foreach (Type b in line)
                foreach (FieldInfo f in b.GetFields(Own))
                    if (!f.IsNotSerialized && !f.IsInitOnly && (f.IsPublic || f.IsDefined(typeof(SerializeField), false)) && CanStore(f.FieldType, false)) all.Add(f);
            return _fields[t] = all;
        }

        private static bool CanStore(Type t, bool inside)
        {
            if (t.IsArray) return !inside && t.GetArrayRank() == 1 && CanStore(t.GetElementType(), true);
            if (t.IsGenericType) return !inside && t.GetGenericTypeDefinition() == typeof(List<>) && CanStore(t.GetGenericArguments()[0], true);
            if (t.IsEnum || t.IsPrimitive || t == typeof(string) || typeof(Object).IsAssignableFrom(t)) return true;
            if (t.Assembly == typeof(Object).Assembly)
                return t == typeof(Vector2) || t == typeof(Vector3) || t == typeof(Vector4) || t == typeof(Quaternion) || t == typeof(Color) || t == typeof(Color32) || t == typeof(Rect)
                    || t == typeof(RectOffset) || t == typeof(LayerMask) || t == typeof(AnimationCurve) || t == typeof(Bounds) || t == typeof(Matrix4x4) || t == typeof(Gradient);
            return t.Assembly != typeof(object).Assembly && !t.IsInterface && !t.IsAbstract && (t.Attributes & TypeAttributes.Serializable) != 0;
        }

        private object Value(Source s, Reader r, Type t, int depth)
        {
            bool list = t.IsGenericType;
            if (!t.IsArray && !list)
            {
                object v = One(s, r, t, depth);
                r.Align();
                return v;
            }
            Type item = list ? t.GetGenericArguments()[0] : t.GetElementType();
            Array a = Array.CreateInstance(item, r.Int());
            for (int i = 0; i < a.Length; i++) a.SetValue(One(s, r, item, depth), i);
            r.Align();
            return list ? Activator.CreateInstance(t, new object[] { a }) : a;
        }

        private object One(Source s, Reader r, Type t, int depth)
        {
            if (t.IsEnum) return Enum.ToObject(t, One(s, r, Enum.GetUnderlyingType(t), depth));
            if (t == typeof(string)) return r.Text();
            if (t == typeof(bool)) return r.Bool();
            if (t == typeof(byte)) return r.Byte();
            if (t == typeof(sbyte)) return (sbyte)r.Byte();
            if (t == typeof(short)) return r.Short();
            if (t == typeof(ushort)) return (ushort)r.Short();
            if (t == typeof(int)) return r.Int();
            if (t == typeof(uint)) return (uint)r.Int();
            if (t == typeof(long)) return r.Long();
            if (t == typeof(ulong)) return (ulong)r.Long();
            if (t == typeof(float)) return r.Float();
            if (t == typeof(double)) return r.Double();
            if (typeof(Object).IsAssignableFrom(t)) return Find(s, r.Link(), t);
            if (t == typeof(Vector2)) return new Vector2(r.Float(), r.Float());
            if (t == typeof(Vector3)) return new Vector3(r.Float(), r.Float(), r.Float());
            if (t == typeof(Vector4)) return new Vector4(r.Float(), r.Float(), r.Float(), r.Float());
            if (t == typeof(Quaternion)) return new Quaternion(r.Float(), r.Float(), r.Float(), r.Float());
            if (t == typeof(Color)) return new Color(r.Float(), r.Float(), r.Float(), r.Float());
            if (t == typeof(Rect)) return new Rect(r.Float(), r.Float(), r.Float(), r.Float());
            if (t == typeof(Color32)) return new Color32(r.Byte(), r.Byte(), r.Byte(), r.Byte());
            if (t == typeof(RectOffset)) return new RectOffset(r.Int(), r.Int(), r.Int(), r.Int());
            if (t == typeof(LayerMask)) return (LayerMask)r.Int();
            if (t == typeof(Bounds)) { Vector3 center = new Vector3(r.Float(), r.Float(), r.Float()); return new Bounds(center, 2 * new Vector3(r.Float(), r.Float(), r.Float())); }
            if (t == typeof(Matrix4x4)) { r.At += 64; return Matrix4x4.identity; }
            if (t == typeof(Gradient)) { r.At += 68; return new Gradient(); }
            if (t == typeof(AnimationCurve))
            {
                Keyframe[] keys = new Keyframe[r.Int()];
                for (int i = 0; i < keys.Length; i++) keys[i] = new Keyframe(r.Float(), r.Float(), r.Float(), r.Float());
                r.At += 12;
                return new AnimationCurve(keys);
            }
            // Unity stops here too.
            if (depth > 7) return null;
            object o = t.IsValueType || t.GetConstructor(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, Type.EmptyTypes, null) != null
                ? Activator.CreateInstance(t, true) : System.Runtime.Serialization.FormatterServices.GetUninitializedObject(t);
            foreach (FieldInfo f in Stored(t)) f.SetValue(o, Value(s, r, f.FieldType, depth + 1));
            return o;
        }

        private static void SkipHead(Reader r) { r.Link(); r.Byte(); r.Align(); r.Link(); }

        /// <param name="last">The last field that is read, or null for all of them.</param>
        private void Fill(Source s, long id, Object target, string last)
        {
            Reader r = Open(s, id);
            SkipHead(r);
            string name = r.Text();
            if (target is ScriptableObject) target.name = name;
            foreach (FieldInfo f in Stored(target.GetType()))
            {
                f.SetValue(target, Value(s, r, f.FieldType, 0));
                if (f.Name == last) return;
            }
            if (r.Left != 0) throw new IOException(target.GetType() + " in " + s.Name + " was not read right, " + r.Left + " bytes are left.");
        }

        /// <summary>What a script points to. Models, sounds and everything else the toolbar can do without stay empty.</summary>
        private Object Find(Source s, Link l, Type t)
        {
            if (l.Id == 0) return null;
            Source g = Follow(s, l);
            Entry e;
            Object o;
            if (g == null || !g.Entries.TryGetValue(l.Id, out e)) return null;
            if (g.Made.TryGetValue(l.Id, out o)) return t.IsInstanceOfType(o) ? o : null;
            if (e.Class == ScriptId && Array.IndexOf(Assets, t) >= 0)
            {
                Type made = TypeOf(g, g.ScriptLinks[g.Scripts[e.Type]]);
                if (made == null || !t.IsAssignableFrom(made)) return null;
                o = g.Made[l.Id] = ScriptableObject.CreateInstance(made);
                Fill(g, l.Id, o, null);
                if (made == typeof(UIDynamicFont)) ((UIDynamicFont)o).material = new Material(Shader.Find("UI/Dynamic Font Shader"));
                return o;
            }
            if (e.Class == MaterialId && t == typeof(Material)) return g.Made[l.Id] = Paint(g, l.Id);
            if (e.Class == TextureId && t == typeof(Texture2D)) return g.Made[l.Id] = Picture(g, l.Id, false);
            if (e.Class == FontId && t == typeof(Font)) return g.Made[l.Id] = _fonts(Open(g, l.Id).Text());
            return null;
        }

        // Pictures

        /// <summary>A material with only its main picture. The shader is our own, because the game's cannot be read here.</summary>
        private Material Paint(Source s, long id)
        {
            Material m = new Material(Shader.Find("UI/Default UI Shader"));
            Reader r = Open(s, id);
            m.name = r.Text();
            r.Link(); r.Text(); r.Int(); r.Byte(); r.Byte(); r.Align(); r.Int();
            for (int n = r.Int(); n > 0; n--) { r.Text(); r.Text(); }
            for (int n = r.Int(); n > 0; n--) r.Text();
            for (int n = r.Int(); n > 0; n--)
            {
                string slot = r.Text();
                Link l = r.Link();
                r.At += 16;
                Source g = slot == "_MainTex" && l.Id != 0 ? Follow(s, l) : null;
                if (g != null) m.mainTexture = Picture(g, l.Id, true);
            }
            return m;
        }

        /// <param name="painted">False for the small pictures an atlas was made from. Only their size is used.</param>
        private Texture2D Picture(Source s, long id, bool painted)
        {
            Reader r = Open(s, id);
            string name = r.Text();
            int wide = r.Int(), tall = r.Int();
            r.Int();
            TextureFormat format = (TextureFormat)r.Int();
            int steps = r.Int();
            if (!painted) return new Texture2D(wide, tall, TextureFormat.Alpha8, false) { name = name };
            r.Bool(); r.Bool(); r.Align();
            r.At += 8;
            FilterMode filter = (FilterMode)r.Int();
            r.At += 8;
            TextureWrapMode wrap = (TextureWrapMode)r.Int();
            r.Int();
            bool linear = r.Int() == 0;
            byte[] data = r.Bytes(r.Int());
            r.Align();
            long at = (uint)r.Int();
            int size = r.Int();
            string file = r.Text();
            // The picture of a font is empty here. The font draws it itself.
            if (data.Length == 0 && size == 0) return null;
            if (data.Length == 0) using (FileStream f = File.OpenRead(Path.Combine(_folder, Path.GetFileName(file)))) { f.Position = at; data = new BinaryReader(f).ReadBytes(size); }
            Texture2D t = new Texture2D(wide, tall, format, steps > 1, linear) { name = name, filterMode = filter, wrapMode = wrap };
            t.LoadRawTextureData(data);
            t.Apply(false, false);
            return t;
        }

        // Parts of the interface

        /// <summary>Makes the part of the interface that has this script, with everything in it. It stays turned off when its parent is off.</summary>
        public GameObject Make(string file, Type script, Transform parent)
        {
            Source s = Open(file);
            foreach (KeyValuePair<long, Entry> e in s.Entries)
            {
                if (e.Value.Class != ScriptId || TypeOf(s, s.ScriptLinks[s.Scripts[e.Value.Type]]) != script) continue;
                Reader g = Open(s, Open(s, e.Key).Link().Id);
                g.Int();
                // The first part of everything is its place among the others.
                return Finish(Make(s, g.Link().Id, parent));
            }
            throw new Exception(script + " was not found in " + file + ".");
        }

        private GameObject Finish(GameObject o)
        {
            foreach (Unfilled u in _unfilled) Fill(u.File, u.Id, u.Target, null);
            _unfilled.Clear();
            return o;
        }

        private string NameOf(Source s, long go)
        {
            Reader r = Open(s, go);
            r.At = 4 + 12 * r.Int() + 4;
            return r.Text();
        }

        private GameObject Make(Source s, long transform, Transform parent)
        {
            Reader r = Open(s, transform);
            long id = r.Link().Id;
            Quaternion turn = new Quaternion(r.Float(), r.Float(), r.Float(), r.Float());
            Vector3 at = new Vector3(r.Float(), r.Float(), r.Float()), scale = new Vector3(r.Float(), r.Float(), r.Float());
            Reader g = Open(s, id);
            Link[] parts = new Link[g.Int()];
            for (int i = 0; i < parts.Length; i++) parts[i] = g.Link();
            int layer = g.Int();
            string name = g.Text();
            g.Short();
            GameObject o = new GameObject(name) { layer = layer };
            o.transform.SetParent(parent, false);
            o.transform.localPosition = at;
            o.transform.localRotation = turn;
            o.transform.localScale = scale;
            o.SetActive(g.Bool());
            s.Made[id] = o;
            s.Made[transform] = o.transform;
            foreach (Link l in parts) if (s.Entries[l.Id].Class == ScriptId) AddScript(s, l.Id, o);
            int kids = r.Int();
            if (!Hollow(name)) for (; kids > 0; kids--) Make(s, r.Link().Id, o.transform);
            return o;
        }

        private Component AddScript(Source s, long id, GameObject o)
        {
            Entry e = s.Entries[id];
            Type t = TypeOf(s, s.ScriptLinks[s.Scripts[e.Type]]);
            if (t == null || !Wants(t))
            {
                string name = t == null ? "?" : t.Name;
                int n;
                LeftOut.TryGetValue(name, out n);
                LeftOut[name] = n + 1;
                return null;
            }
            Reader r = Open(s, id);
            r.Link();
            bool on = r.Bool();
            Component c = o.AddComponent(t);
            if (c == null) throw new Exception(t + " could not be added to " + o.name + ".");
            if (!on) ((MonoBehaviour)c).enabled = false;
            s.Made[id] = c;
            _unfilled.Add(new Unfilled { File = s, Id = id, Target = c });
            return c;
        }

        // Roads, buildings, cars and people

        /// <summary>The ones with these names, each with the script that runs it. What they point to has to be made before them.</summary>
        /// <param name="last">The last field that is read, or null for all of them.</param>
        public List<T> Prefabs<T>(Transform parent, string last, params string[] names) where T : PrefabInfo
        {
            List<T> all = new List<T>();
            List<string> files = new List<string>(Directory.GetFiles(_folder, "sharedassets*.assets"));
            files.Add("resources.assets");
            foreach (string file in files)
            {
                Source s = Open(Path.GetFileName(file));
                Dictionary<int, bool> kinds = new Dictionary<int, bool>();
                foreach (KeyValuePair<long, Entry> e in s.Entries)
                {
                    if (e.Value.Class != ScriptId) continue;
                    bool right;
                    if (!kinds.TryGetValue(e.Value.Type, out right)) right = kinds[e.Value.Type] = TypeOf(s, s.ScriptLinks[s.Scripts[e.Value.Type]]) == typeof(T);
                    if (!right || s.Made.ContainsKey(e.Key)) continue;
                    string name = NameOf(s, Open(s, e.Key).Link().Id);
                    if (Array.IndexOf(names, name) >= 0 && !all.Exists(delegate(T p) { return p.name == name; })) all.Add((T)Prefab(s, e.Key, typeof(T), parent, last));
                }
            }
            return all;
        }

        private PrefabInfo Prefab(Source s, long id, Type t, Transform parent, string last)
        {
            Reader r = Open(s, id);
            long go = r.Link().Id;
            Reader g = Open(s, go);
            Link[] parts = new Link[g.Int()];
            for (int i = 0; i < parts.Length; i++) parts[i] = g.Link();
            GameObject o = new GameObject(NameOf(s, go));
            o.transform.SetParent(parent, false);
            PrefabInfo info = (PrefabInfo)o.AddComponent(t);
            s.Made[id] = info;
            Fill(s, id, info, last);
            foreach (Link l in parts)
            {
                Entry e = s.Entries[l.Id];
                Type kind = e.Class == ScriptId ? TypeOf(s, s.ScriptLinks[s.Scripts[e.Type]]) : null;
                if (kind == null || !typeof(PrefabAI).IsAssignableFrom(kind)) continue;
                Fill(s, l.Id, s.Made[l.Id] = o.AddComponent(kind), null);
            }
            info.OnAfterDeserialize();
            return info;
        }
    }
}
