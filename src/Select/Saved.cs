using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Formatters.Binary;
using System.Text;
using System.Xml;

namespace CS1Select
{
    /// <summary>A place or a direction, without Unity.</summary>
    public struct Spot3
    {
        public float X, Y, Z;
        public Spot3(float x, float y, float z) { X = x; Y = y; Z = z; }
    }

    public enum Sort { Building, Node, Segment, Prop, Tree }

    /// <summary>What another mod knows about something, as that mod has written it.</summary>
    public class SavedNote { public string Mod, Version, Data; }

    /// <summary>One thing in a file. The names and the meaning of the first ones are Move It's.</summary>
    public class SavedThing
    {
        public Sort Sort;
        public uint Id;
        public string What = "", Marks = "None";
        public Spot3 At;
        public float Angle, Land;
        public bool Custom;
        public readonly List<SavedNote> Notes = new List<SavedNote>();

        // A building
        public int Length;
        public bool Part;
        /// <summary>The parts of a building with their own nodes, and its nodes.</summary>
        public readonly List<SavedThing> Inside = new List<SavedThing>();

        // A node
        public SavedThing Pillar;
        public readonly List<SavedThing> Roads = new List<SavedThing>();

        // A prop or a tree
        public bool Single, Fixed;

        // A road
        public ushort From, To;
        public Spot3 FromAt, ToAt, Start, End;
        public bool SmoothStart, SmoothEnd, Invert;
        public string Tree = "", Look;
        public uint[] Lanes;

        // What Move It does not write. It passes over what it does not know, so it can read these files too.
        /// <summary>The roads inside a building, or null when the file does not tell.</summary>
        public List<SavedThing> Own;
        /// <summary>How high a node was over the land when it was built, or -1.</summary>
        public int Elevation = -1;
        /// <summary>The sides of a road that have squares for houses, or null.</summary>
        public string Zones;
    }

    /// <summary>
    /// A selection in a file. It is the format of Move It (MIT, Quboid and SamsamTS), so files can go both ways. Files come from other players too:
    /// nothing in one is trusted, and only plain values are taken from it. This file must stay free of Unity.
    /// </summary>
    public class Saved
    {
        /// <summary>The version of Move It that has this format. Before 2.9.9 the height of the land was the one at the middle of the map.</summary>
        private const string Format = "2.10.10";
        private const string Ours = "cs1_select", Schema = "http://www.w3.org/2001/XMLSchema-instance", ListOfNumbers = "System.Collections.Generic.List`1[[System.UInt32,";
        private const int Deepest = 16;

        public Spot3 Middle;
        /// <summary>The height of the land in the middle.</summary>
        public float Land;
        public readonly List<SavedThing> Things = new List<SavedThing>();
        /// <summary>Things from Procedural Objects, which cannot be made here.</summary>
        public int Unknown;

        // Writing

        public void Write(Stream to)
        {
            XmlWriterSettings how = new XmlWriterSettings { Indent = true, Encoding = new UTF8Encoding(false), CloseOutput = false };
            using (XmlWriter w = XmlWriter.Create(to, how))
            {
                w.WriteStartDocument();
                w.WriteStartElement("Selection");
                w.WriteAttributeString("xmlns", "xsi", null, Schema);
                Put(w, "center", Middle);
                w.WriteElementString("version", Format);
                Put(w, "includesPO", false);
                Put(w, "terrainHeight", Land);
                foreach (SavedThing t in Things) Put(w, "state", t);
                w.WriteEndElement();
                w.WriteEndDocument();
            }
        }

        private static void Put(XmlWriter w, string name, Spot3 at)
        {
            w.WriteStartElement(name);
            Put(w, "x", at.X); Put(w, "y", at.Y); Put(w, "z", at.Z);
            w.WriteEndElement();
        }

        private static void Put(XmlWriter w, string name, float x) { w.WriteElementString(name, XmlConvert.ToString(x)); }
        private static void Put(XmlWriter w, string name, bool x) { w.WriteElementString(name, XmlConvert.ToString(x)); }
        private static void Put(XmlWriter w, string name, long x) { w.WriteElementString(name, XmlConvert.ToString(x)); }

        private static void Put(XmlWriter w, string name, SavedThing t)
        {
            w.WriteStartElement(name);
            w.WriteAttributeString("xsi", "type", Schema, t.Sort + "State");
            // Move It needs the number before the name.
            Put(w, "position", t.At);
            Put(w, "angle", t.Angle);
            Put(w, "terrainHeight", t.Land);
            Put(w, "isCustomContent", t.Custom);
            Put(w, "id", (long)t.Id);
            w.WriteElementString("prefabName", t.What);
            w.WriteStartElement("IntegrationEntry_List");
            foreach (SavedNote n in t.Notes)
            {
                w.WriteStartElement("IntegrationEntry_Item");
                w.WriteElementString("ID", n.Mod); w.WriteElementString("Version", n.Version); w.WriteElementString("Data", n.Data);
                w.WriteEndElement();
            }
            w.WriteEndElement();
            switch (t.Sort)
            {
                case Sort.Building:
                    w.WriteElementString("flags", t.Marks);
                    Put(w, "length", (long)t.Length);
                    Put(w, "isSubInstance", t.Part);
                    Put(w, "isHidden", false);
                    foreach (SavedThing i in t.Inside) Put(w, "subStates", i);
                    break;
                case Sort.Node:
                    w.WriteElementString("flags", t.Marks);
                    if (t.Pillar != null) Put(w, "pillarState", t.Pillar);
                    // Always eight, for the eight roads a node has room for.
                    for (int i = 0; i < 8; i++)
                    {
                        w.WriteStartElement("segmentsSave");
                        Put(w, "startDirection", i < t.Roads.Count ? t.Roads[i].Start : new Spot3());
                        Put(w, "endDirection", i < t.Roads.Count ? t.Roads[i].End : new Spot3());
                        w.WriteEndElement();
                    }
                    foreach (SavedThing r in t.Roads) Put(w, "segmentsList", (long)(r.Id & 0xFFFF));
                    break;
                case Sort.Segment:
                    Put(w, "startNodeId", (long)t.From); Put(w, "endNodeId", (long)t.To);
                    Put(w, "startPosition", t.FromAt); Put(w, "endPosition", t.ToAt);
                    Put(w, "startDirection", t.Start); Put(w, "endDirection", t.End);
                    Put(w, "smoothStart", t.SmoothStart); Put(w, "smoothEnd", t.SmoothEnd); Put(w, "invert", t.Invert);
                    w.WriteElementString("treeInfoName", t.Tree);
                    if (t.Look != null) w.WriteElementString("NS_ModifiersBase64", t.Look);
                    if (t.Lanes != null) w.WriteElementString("LaneIDsBase64", Pack(t.Lanes));
                    Put(w, "startNode", (long)t.From); Put(w, "endNode", (long)t.To);
                    break;
                default:
                    Put(w, "single", t.Single); Put(w, "fixedHeight", t.Fixed);
                    break;
            }
            bool look = t.Sort == Sort.Node && t.Look != null;
            if (t.Own != null || t.Elevation >= 0 || t.Zones != null || look)
            {
                w.WriteStartElement(Ours);
                if (t.Elevation >= 0) Put(w, "elevation", (long)t.Elevation);
                if (t.Zones != null) w.WriteElementString("zones", t.Zones);
                if (look) w.WriteElementString("look", t.Look);
                if (t.Own != null) { Put(w, "inside", true); foreach (SavedThing r in t.Own) Put(w, "road", r); }
                w.WriteEndElement();
            }
            w.WriteEndElement();
        }

        // Reading

        private class Tag
        {
            public string Name, Type, Text = "";
            public readonly List<Tag> In = new List<Tag>();

            public Tag Get(string name) { foreach (Tag t in In) if (t.Name == name) return t; return null; }
            public string Say(string name) { Tag t = Get(name); return t == null ? null : t.Text; }

            public float Number(string name)
            {
                string s = Say(name);
                if (s == null) return 0f;
                float x = XmlConvert.ToSingle(s);
                if (float.IsNaN(x) || float.IsInfinity(x)) throw new FormatException("The file has a " + name + " that is no number.");
                return x;
            }

            public bool Is(string name) { string s = Say(name); return s != null && XmlConvert.ToBoolean(s.Trim()); }

            public uint Whole(string name, uint most)
            {
                string s = Say(name);
                uint x = s == null ? 0 : XmlConvert.ToUInt32(s);
                if (x > most) throw new FormatException("The file has a " + name + " that is too large.");
                return x;
            }

            public Spot3 Place(string name) { Tag t = Get(name); return t == null ? new Spot3() : new Spot3(t.Number("x"), t.Number("y"), t.Number("z")); }
        }

        /// <exception cref="FormatException">It is something else, or a part of it is missing or wrong.</exception>
        public static Saved Read(Stream from)
        {
            try
            {
                XmlReaderSettings how = new XmlReaderSettings { ProhibitDtd = true, XmlResolver = null, IgnoreComments = true, IgnoreWhitespace = true, IgnoreProcessingInstructions = true, CloseInput = false };
                Tag all;
                using (XmlReader r = XmlReader.Create(from, how)) { r.MoveToContent(); all = Take(r, 0); while (r.Read()) { } }
                if (all.Name != "Selection") throw new FormatException("The file is not a selection.");
                Saved s = new Saved { Middle = all.Place("center"), Land = all.Number("terrainHeight") };
                foreach (Tag t in all.In)
                {
                    if (t.Name != "state") continue;
                    SavedThing one = Thing(t);
                    if (one == null) s.Unknown++; else s.Things.Add(one);
                }
                if (IsOld(all.Say("version")) && s.Things.Count > 0) s.Land = s.Things[0].Land;
                return s;
            }
            catch (XmlException e) { throw new FormatException("The file is damaged. " + e.Message, e); }
            catch (OverflowException e) { throw new FormatException("The file has a number that is too large. " + e.Message, e); }
        }

        private static bool IsOld(string version)
        {
            if (string.IsNullOrEmpty(version)) return false;
            try { return new Version(version).CompareTo(new Version(2, 9, 9)) < 0; }
            catch (ArgumentException e) { throw new FormatException("The file has no proper version.", e); }
        }

        private static Tag Take(XmlReader r, int deep)
        {
            if (deep > Deepest) throw new FormatException("The file has too many things inside each other.");
            Tag t = new Tag { Name = r.LocalName, Type = r.GetAttribute("type", Schema) };
            if (r.IsEmptyElement) return t;
            while (r.Read() && r.NodeType != XmlNodeType.EndElement)
            {
                if (r.NodeType == XmlNodeType.Element) t.In.Add(Take(r, deep + 1));
                else if (r.NodeType == XmlNodeType.Text || r.NodeType == XmlNodeType.CDATA) t.Text += r.Value;
            }
            return t;
        }

        /// <param name="type">What it is when it does not say so itself.</param>
        private static SavedThing Thing(Tag t, params string[] type)
        {
            string kind = t.Type ?? (type.Length > 0 ? type[0] : "");
            kind = kind.Substring(kind.IndexOf(':') + 1);
            Sort sort;
            switch (kind)
            {
                case "BuildingState": sort = Sort.Building; break;
                case "NodeState": sort = Sort.Node; break;
                case "SegmentState": sort = Sort.Segment; break;
                case "PropState": sort = Sort.Prop; break;
                case "TreeState": sort = Sort.Tree; break;
                default: return null;
            }
            SavedThing s = new SavedThing { Sort = sort, Id = t.Whole("id", uint.MaxValue), What = t.Say("prefabName") ?? "", At = t.Place("position"), Angle = t.Number("angle"), Land = t.Number("terrainHeight"), Custom = t.Is("isCustomContent") };
            Tag notes = t.Get("IntegrationEntry_List"), ours = t.Get(Ours);
            if (notes != null) foreach (Tag n in notes.In)
            {
                SavedNote note = new SavedNote { Mod = n.Say("ID"), Version = n.Say("Version"), Data = n.Say("Data") };
                if (!string.IsNullOrEmpty(note.Mod) && !string.IsNullOrEmpty(note.Data)) s.Notes.Add(note);
            }
            switch (sort)
            {
                case Sort.Building:
                    s.Marks = t.Say("flags") ?? "";
                    s.Length = (int)t.Whole("length", 255);
                    s.Part = t.Is("isSubInstance");
                    foreach (Tag i in t.In) if (i.Name == "subStates") { SavedThing one = Thing(i); if (one != null) s.Inside.Add(one); }
                    break;
                case Sort.Node:
                    s.Marks = t.Say("flags") ?? "";
                    Tag pillar = t.Get("pillarState");
                    if (pillar != null) s.Pillar = Thing(pillar, "BuildingState");
                    break;
                case Sort.Segment:
                    s.From = (ushort)t.Whole("startNodeId", ushort.MaxValue); s.To = (ushort)t.Whole("endNodeId", ushort.MaxValue);
                    s.FromAt = t.Place("startPosition"); s.ToAt = t.Place("endPosition");
                    s.Start = t.Place("startDirection"); s.End = t.Place("endDirection");
                    s.SmoothStart = t.Is("smoothStart"); s.SmoothEnd = t.Is("smoothEnd"); s.Invert = t.Is("invert");
                    s.Tree = t.Say("treeInfoName") ?? "";
                    s.Look = Full(t.Say("NS_ModifiersBase64"));
                    s.Lanes = Unpack(t.Say("LaneIDsBase64"));
                    break;
                default:
                    s.Single = t.Is("single"); s.Fixed = t.Is("fixedHeight");
                    break;
            }
            if (ours == null) return s;
            if (ours.Get("elevation") != null) s.Elevation = (int)ours.Whole("elevation", 255);
            s.Zones = ours.Say("zones");
            if (sort == Sort.Node) s.Look = Full(ours.Say("look"));
            if (ours.Is("inside"))
            {
                s.Own = new List<SavedThing>();
                foreach (Tag r in ours.In) if (r.Name == "road") { SavedThing one = Thing(r); if (one != null && one.Sort == Sort.Segment) s.Own.Add(one); }
            }
            return s;
        }

        private static string Full(string text) { return string.IsNullOrEmpty(text) ? null : text; }

        // The numbers of the lanes. Move It keeps them as a list that .NET has packed, and such a package can hold anything at all.

        private class OnlyNumbers : SerializationBinder
        {
            public override Type BindToType(string assembly, string type)
            {
                if (type.StartsWith(ListOfNumbers, StringComparison.Ordinal)) return typeof(List<uint>);
                throw new SerializationException("The file has a " + type + " where the numbers of the lanes should be.");
            }
        }

        public static string Pack(uint[] lanes)
        {
            MemoryStream m = new MemoryStream();
            new BinaryFormatter { AssemblyFormat = System.Runtime.Serialization.Formatters.FormatterAssemblyStyle.Simple }.Serialize(m, new List<uint>(lanes));
            return Convert.ToBase64String(m.ToArray());
        }

        /// <returns>Null when there are none, or they cannot be read. A road can be made without, but then some rules of its lanes are lost.</returns>
        public static uint[] Unpack(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            try
            {
                List<uint> all = new BinaryFormatter { Binder = new OnlyNumbers() }.Deserialize(new MemoryStream(Convert.FromBase64String(text))) as List<uint>;
                return all == null ? null : all.ToArray();
            }
            catch (Exception) { return null; }
        }
    }

    /// <summary>The game's marks on things, as names with spaces between them. That is how .NET writes them, and a name says the same after an update.</summary>
    public static class MarkNames
    {
        public static string Write(Type marks, int bits)
        {
            string all = "";
            for (int i = 0; i < 32; i++)
            {
                object one = Enum.ToObject(marks, 1 << i);
                if ((bits & 1 << i) != 0 && Enum.IsDefined(marks, one)) all += (all == "" ? "" : " ") + Enum.GetName(marks, one);
            }
            return all == "" ? "None" : all;
        }

        /// <summary>Names that the game does not have any more are passed over.</summary>
        public static int Read(Type marks, string names)
        {
            int bits = 0;
            foreach (string name in names.Split(' ', '\t', '\r', '\n')) if (name != "" && Enum.IsDefined(marks, name)) bits |= Convert.ToInt32(Enum.Parse(marks, name));
            return bits;
        }
    }

    /// <summary>The folder with the files. It is Move It's own, so that what has been saved with the one can be found with the other.</summary>
    public class SavedFiles
    {
        public class One { public string Name; public DateTime Date; }

        private const string End = ".xml", Fresh = ".new", Old = ".old";
        public const int Longest = 60;
        private static readonly string[] Taken = { "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9" };

        private readonly string _folder;

        public SavedFiles(string folder) { _folder = folder; }

        private string PathOf(string name) { return Path.Combine(_folder, name + End); }
        public bool Has(string name) { return File.Exists(PathOf(name)); }

        /// <summary>The newest first. Those in folders inside it have the name of the folder in front.</summary>
        public List<One> List()
        {
            List<One> all = new List<One>();
            if (!Directory.Exists(_folder)) return all;
            string root = Path.GetFullPath(_folder).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            foreach (string path in Directory.GetFiles(root, "*" + End, SearchOption.AllDirectories))
            {
                // Windows also finds .xmlx with this.
                if (!path.EndsWith(End, StringComparison.OrdinalIgnoreCase)) continue;
                all.Add(new One { Name = path.Substring(root.Length, path.Length - root.Length - End.Length), Date = File.GetLastWriteTime(path) });
            }
            all.Sort(delegate(One a, One b) { int c = b.Date.CompareTo(a.Date); return c != 0 ? c : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase); });
            return all;
        }

        /// <summary>The name as it can be used for a file, or null when it cannot.</summary>
        public static string Proper(string name)
        {
            name = (name ?? "").Trim().TrimEnd('.', ' ');
            if (name == "" || name.Length > Longest || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return null;
            string first = name.Split('.')[0].Trim();
            return Array.Exists(Taken, delegate(string t) { return string.Equals(t, first, StringComparison.OrdinalIgnoreCase); }) ? null : name;
        }

        /// <summary>Writes it beside the old one first. If something goes wrong on the way, the old one is still there.</summary>
        public void Save(string name, Saved what)
        {
            Directory.CreateDirectory(_folder);
            string path = PathOf(name), fresh = path + Fresh, old = path + Old;
            try
            {
                using (FileStream f = new FileStream(fresh, FileMode.Create, FileAccess.Write)) what.Write(f);
                if (!File.Exists(path)) { File.Move(fresh, path); return; }
                File.Delete(old);
                File.Move(path, old);
                try { File.Move(fresh, path); }
                catch { File.Move(old, path); throw; }
                File.Delete(old);
            }
            finally { if (File.Exists(fresh)) File.Delete(fresh); }
        }

        public Saved Load(string name) { using (FileStream f = new FileStream(PathOf(name), FileMode.Open, FileAccess.Read, FileShare.Read)) return Saved.Read(f); }
        public void Remove(string name) { File.Delete(PathOf(name)); }
    }
}
