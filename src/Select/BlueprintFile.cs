using System;
using System.Collections.Generic;
using UnityEngine;

namespace CS1Select
{
    /// <summary>To a file, and back from one. In the thread that draws, because the other mods are asked.</summary>
    public partial class Blueprint
    {
        /// <summary>The colors in a file are written as the small mod for Move It writes them, so Move It can give them back too.</summary>
        private const string ColorNote = "CS1_Select.Colors";

        /// <summary>The height of the land in the middle, for one that comes from a file, and can be from another map.</summary>
        public float? Land { get; private set; }
        public bool Loaded { get { return Land.HasValue; } }

        private static Spot3 To(Vector3 v) { return new Spot3(v.x, v.y, v.z); }
        private static Vector3 From(Spot3 v) { return new Vector3(v.X, v.Y, v.Z); }

        // Writing

        /// <summary>Call Ask first.</summary>
        public Saved Write()
        {
            Saved s = new Saved { Middle = To(Middle), Land = Placing.Land(Middle) };
            Dictionary<Item, SavedThing> nodes = new Dictionary<Item, SavedThing>();
            foreach (Item h in _houses)
            {
                SavedThing whole = House(h, nodes);
                // Move It has the parts first, and then the nodes of the building itself.
                foreach (Item p in h.Parts) { SavedThing part = House(p, nodes); part.Part = true; whole.Inside.Insert(h.Parts.IndexOf(p), part); }
                if (!h.Tied) { whole.Own = new List<SavedThing>(); foreach (Item r in h.Roads) whole.Own.Add(Segment(r, nodes)); }
                s.Things.Add(whole);
            }
            foreach (Item n in _nodes) s.Things.Add(Node(n, nodes));
            foreach (Item i in _small)
            {
                SavedThing t = Thing(i, i.What is PropInfo ? Sort.Prop : Sort.Tree);
                t.Single = i.Single; t.Fixed = i.Fixed;
                if (i.Color >= 0) t.Notes.Add(new SavedNote { Mod = ColorNote, Version = "1.0", Data = Shade.Write(i.Color) });
                s.Things.Add(t);
            }
            foreach (Item r in _roads) s.Things.Add(Segment(r, nodes));
            return s;
        }

        private static SavedThing Thing(Item i, Sort sort)
        {
            SavedThing t = new SavedThing { Sort = sort, Id = i.Id.RawData, What = i.What.name, At = To(i.At), Angle = i.Angle, Land = i.Land, Custom = i.What.m_isCustomContent };
            if (i.Answers != null) Others.Write(i.Id, i.Answers, t.Notes);
            return t;
        }

        private static SavedThing House(Item h, Dictionary<Item, SavedThing> nodes)
        {
            SavedThing t = Thing(h, Sort.Building);
            t.Marks = MarkNames.Write(typeof(Building.Flags), h.Flags);
            t.Length = h.Length;
            foreach (Item n in h.Nodes) t.Inside.Add(Node(n, nodes));
            return t;
        }

        private static SavedThing Node(Item n, Dictionary<Item, SavedThing> nodes)
        {
            SavedThing t = nodes[n] = Thing(n, Sort.Node);
            t.Marks = MarkNames.Write(typeof(NetNode.Flags), n.Flags);
            t.Elevation = n.Elevation;
            t.Look = Skins.Write(n.Look);
            if (n.Pillar != null) { t.Pillar = Thing(n.Pillar, Sort.Building); t.Pillar.Marks = MarkNames.Write(typeof(Building.Flags), n.Pillar.Flags); }
            return t;
        }

        private static SavedThing Segment(Item r, Dictionary<Item, SavedThing> nodes)
        {
            SavedThing t = Thing(r, Sort.Segment);
            // Move It has no land for roads.
            t.Land = 0f;
            t.From = r.From.Id.NetNode; t.To = r.To.Id.NetNode;
            t.FromAt = To(r.From.At); t.ToAt = To(r.To.At);
            t.Start = To(r.Start); t.End = To(r.End);
            t.SmoothStart = Smooth(r.From); t.SmoothEnd = Smooth(r.To);
            t.Invert = ((NetSegment.Flags)r.Flags & NetSegment.Flags.Invert) != 0;
            if (r.Tree != null) t.Tree = r.Tree.name;
            t.Look = Skins.Write(r.Look);
            t.Lanes = r.Lanes;
            t.Zones = MarkNames.Write(typeof(NetSegment.Flags2), (int)Around.Sides(r.Flags2, r.Blocks));
            foreach (Item n in new Item[] { r.From, r.To }) { SavedThing node; if (nodes.TryGetValue(n, out node)) node.Roads.Add(t); }
            return t;
        }

        // Reading

        /// <param name="missing">Gets the names of the assets that the player does not have.</param>
        public static Blueprint Read(Saved s, ICollection<string> missing)
        {
            Blueprint b = new Blueprint { Land = s.Land, Middle = From(s.Middle) };
            // They tell which mods are missing only once.
            HashSet<string> unknown = new HashSet<string>();
            Dictionary<ushort, Item> nodes = new Dictionary<ushort, Item>();
            HashSet<uint> had = new HashSet<uint>();
            List<Item> loose = new List<Item>();
            bool props = Things.HasProps;
            foreach (SavedThing t in s.Things)
            {
                if (t.Sort != Sort.Building) continue;
                Item h = b.House(t, nodes, missing, unknown);
                if (h == null) continue;
                foreach (SavedThing p in PartsOf(t)) { Item part = b.House(p, nodes, missing, unknown); if (part != null) h.Parts.Add(part); }
                // Without them, the roads the game makes in a new building are left as they are.
                h.Tied = t.Own == null;
                if (t.Own != null) foreach (SavedThing r in t.Own) { Item road = Segment(r, nodes, missing, unknown); if (road != null && had.Add(r.Id)) h.Roads.Add(road); }
                b._houses.Add(h);
            }
            foreach (SavedThing t in s.Things)
            {
                if (t.Sort == Sort.Node) { Item n = Node(t, nodes, missing, unknown); if (n != null) loose.Add(n); }
                if (t.Sort != Sort.Tree && (t.Sort != Sort.Prop || !props)) continue;
                Item i = t.Sort == Sort.Prop ? Thing<PropInfo>(t, InstanceType.Prop, missing, unknown) : Thing<TreeInfo>(t, InstanceType.Tree, missing, unknown);
                if (i == null) continue;
                i.Single = t.Single; i.Fixed = t.Fixed;
                foreach (SavedNote n in t.Notes) if (n.Mod == ColorNote) i.Color = Shade.Read(n.Data);
                b._small.Add(i);
            }
            HashSet<Item> used = new HashSet<Item>();
            foreach (SavedThing t in s.Things)
            {
                if (t.Sort != Sort.Segment) continue;
                Item r = Segment(t, nodes, missing, unknown);
                if (r == null || !had.Add(t.Id)) continue;
                used.Add(r.From); used.Add(r.To);
                b._roads.Add(r);
            }
            // A node with no road is nothing.
            b._nodes.AddRange(loose.FindAll(used.Contains));
            if (unknown.Count > 0) Mod.Log("The file has settings for mods that are not here: " + string.Join(", ", new List<string>(unknown).ToArray()) + ".");
            return b;
        }

        /// <summary>All the parts of a building, also when a part has parts of its own.</summary>
        private static IEnumerable<SavedThing> PartsOf(SavedThing t)
        {
            foreach (SavedThing i in t.Inside)
            {
                if (i.Sort != Sort.Building) continue;
                yield return i;
                foreach (SavedThing p in PartsOf(i)) yield return p;
            }
        }

        private static T Find<T>(string name, ICollection<string> missing) where T : PrefabInfo
        {
            T what = string.IsNullOrEmpty(name) ? null : PrefabCollection<T>.FindLoaded(name);
            if (what != null) return what;
            if (!string.IsNullOrEmpty(name) && !missing.Contains(name)) missing.Add(name);
            return null;
        }

        private static Item Thing<T>(SavedThing t, InstanceType type, ICollection<string> missing, ICollection<string> unknown) where T : PrefabInfo
        {
            T what = Find<T>(t.What, missing);
            if (what == null) return null;
            // Only the number is taken from the file. What it is a number of is known already.
            InstanceID id = InstanceID.Empty;
            id.Type = type; id.Index = t.Id & 0xFFFFFF;
            return new Item(id, what, From(t.At), t.Angle, t.Land) { Answers = Others.Read(id, t.Notes, ColorNote, unknown) };
        }

        private Item House(SavedThing t, Dictionary<ushort, Item> nodes, ICollection<string> missing, ICollection<string> unknown)
        {
            Item h = Thing<BuildingInfo>(t, InstanceType.Building, missing, unknown);
            if (h == null) return null;
            h.Flags = MarkNames.Read(typeof(Building.Flags), t.Marks);
            h.Fixed = ((Building.Flags)h.Flags & Building.Flags.FixedHeight) != 0;
            h.Length = t.Length;
            foreach (SavedThing i in t.Inside) if (i.Sort == Sort.Node) { Item n = Node(i, nodes, missing, unknown); if (n != null) h.Nodes.Add(n); }
            return h;
        }

        private static Item Node(SavedThing t, Dictionary<ushort, Item> nodes, ICollection<string> missing, ICollection<string> unknown)
        {
            ushort number = (ushort)(t.Id & 0xFFFF);
            // The nodes of a building can be in the file by themselves too.
            if (nodes.ContainsKey(number)) return null;
            Item n = Thing<NetInfo>(t, InstanceType.NetNode, missing, unknown);
            if (n == null) return null;
            n.Flags = MarkNames.Read(typeof(NetNode.Flags), t.Marks);
            bool ground = ((NetNode.Flags)n.Flags & NetNode.Flags.OnGround) != 0;
            n.Elevation = t.Elevation >= 0 ? (byte)t.Elevation : ground ? (byte)0 : (byte)Mathf.Clamp(Mathf.RoundToInt(Mathf.Abs(t.At.Y - t.Land)), 0, 255);
            n.Look = Skins.Read(t.Look, (NetInfo)n.What);
            if (t.Pillar != null)
            {
                // The game chooses the pillar. Only what was known about the old one is needed, and it does not matter if it is missing here.
                n.Pillar = Thing<BuildingInfo>(t.Pillar, InstanceType.Building, new List<string>(), unknown);
                if (n.Pillar != null) n.Pillar.Flags = MarkNames.Read(typeof(Building.Flags), t.Pillar.Marks);
            }
            return nodes[number] = n;
        }

        private static Item Segment(SavedThing t, Dictionary<ushort, Item> nodes, ICollection<string> missing, ICollection<string> unknown)
        {
            Item from, to;
            Item r = Thing<NetInfo>(t, InstanceType.NetSegment, missing, unknown);
            if (r == null || t.From == t.To || !nodes.TryGetValue(t.From, out from) || !nodes.TryGetValue(t.To, out to)) return null;
            r.From = from; r.To = to;
            r.Land = (from.Land + to.Land) * 0.5f;
            r.Start = From(t.Start); r.End = From(t.End);
            r.Flags = t.Invert ? (int)NetSegment.Flags.Invert : 0;
            if (t.Tree != "") r.Tree = PrefabCollection<TreeInfo>.FindLoaded(t.Tree);
            r.Lanes = t.Lanes;
            r.Look = Skins.Read(t.Look, (NetInfo)r.What);
            // Files from Move It do not tell, and there the road gets what is chosen for new roads.
            r.Flags2 = t.Zones == null ? NetTool.m_zoneGridFlags : (NetSegment.Flags2)MarkNames.Read(typeof(NetSegment.Flags2), t.Zones) & NetSegment.Flags2.ZoneBoth;
            r.Blocks = new ZoneBlock[4];
            return r;
        }
    }
}
