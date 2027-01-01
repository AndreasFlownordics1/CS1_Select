using System;
using System.Collections.Generic;
using ColossalFramework.Math;
using UnityEngine;

namespace CS1Select
{
    /// <summary>Where a copy goes. Without a move everything comes back exactly as it was.</summary>
    public struct Placing
    {
        public Motion Motion;
        public Vector3 Middle;
        public bool Follow;
        /// <summary>Something that was deleted comes back. It keeps its name, its marks and, if it can, its number.</summary>
        public bool Same;
        /// <summary>How much higher the land is than where a file comes from. Things that lie on the land do that anyway.</summary>
        public float Lift;
        /// <summary>The line it is mirrored in, and then it is not moved.</summary>
        public Mirror? Mirror;

        /// <summary>
        /// Something and its parts, where it is put. A house cannot be turned inside out, so its parts and roads keep their places to it, also when the
        /// rest is mirrored.
        /// </summary>
        public Placing Of(Vector3 at, float angle)
        {
            if (Same || !Mirror.HasValue) return this;
            Vector3 to = Flat(at);
            return new Placing { Motion = new Motion(to.x - at.x, Motion.Y, to.z - at.z, Turned(angle) - angle), Middle = at, Follow = Follow };
        }

        /// <summary>The place on the map, with the height it had.</summary>
        public Vector3 Flat(Vector3 at)
        {
            if (Same) return at;
            if (Mirror.HasValue) Mirror.Value.Take(ref at.x, ref at.z); else Motion.Take(Middle.x, Middle.z, ref at.x, ref at.z);
            return at;
        }

        public Vector3 Place(Vector3 at, float land)
        {
            if (Same) return at;
            at = Flat(at);
            at.y += Motion.Y + Lift;
            if (Follow) at.y += Land(at) - land;
            return at;
        }

        public Vector3 Way(Vector3 way)
        {
            if (Same) return way;
            if (Mirror.HasValue) Mirror.Value.Way(ref way.x, ref way.z); else new Motion(0f, 0f, 0f, Motion.Angle).Take(0f, 0f, ref way.x, ref way.z);
            return way;
        }

        public float Turned(float angle) { return !Same && Mirror.HasValue ? Mirror.Value.Turned(angle) : Same || Motion.Angle == 0f ? angle : Mathf.Repeat(angle + Motion.Angle, Mathf.PI * 2f); }

        public static float Land(Vector3 at) { return TerrainManager.instance.SampleOriginalRawHeightSmooth(at); }
    }

    /// <summary>
    /// Some things in the city, with everything that is needed to make them again. The rules for what comes along, and for how each kind of thing is
    /// made, are taken from Move It (MIT, Quboid and SamsamTS). What is done in another way says why.
    /// Remembering, making and removing run in the simulation, asking the other mods and drawing do not.
    /// </summary>
    public partial class Blueprint
    {
        public class Item
        {
            /// <summary>The number it had when it was remembered, the one it has now, and the one of the newest that was made from it.</summary>
            public InstanceID Id, Now, Made;
            public PrefabInfo What;
            public Vector3 At;
            public float Angle, Land;
            public bool Fixed, Single;
            /// <summary>The game's own marks on it.</summary>
            public int Flags;
            public string Name;
            public int Color = Shade.None;
            /// <summary>It is only here because something else is tied to it, and stays in the city.</summary>
            public bool Stays;
            /// <summary>It stays, but what the other mods know about it can get lost all the same.</summary>
            public bool Keeps;
            /// <summary>What the other mods know about it.</summary>
            public object[] Answers;
            public object Look;

            // A building: the ones that belong to it, and its own nodes. Its roads, and those of its parts, are with the whole.
            public readonly List<Item> Parts = new List<Item>(), Nodes = new List<Item>(), Roads = new List<Item>();
            public int Length;
            public byte Level, Rate;
            /// <summary>One of its own roads ends in a node that is not its own.</summary>
            public bool Tied;
            /// <summary>When it is a pillar that is taken alone: the node above it, which stays.</summary>
            public Item Above;

            // A node: the pillar below it, and the building it is a part of when only the node is taken.
            public Item Pillar, Owner;
            /// <summary>The same for a node that stays.</summary>
            public Pillars.Stand Stand;
            public byte Elevation;

            // A road
            public Item From, To;
            public Vector3 Start, End;
            public NetSegment.Flags2 Flags2;
            public TreeInfo Tree;
            public uint[] Lanes;
            public ushort Seed;
            public ZoneBlock[] Blocks;

            public Item(InstanceID id)
            {
                Id = Now = id;
                What = Things.What(id);
                At = Things.At(id);
                Angle = Things.Angle(id);
                Land = Placing.Land(At);
            }

            /// <summary>One that is not in this city.</summary>
            public Item(InstanceID id, PrefabInfo what, Vector3 at, float angle, float land) { Id = Now = id; What = what; At = at; Angle = angle; Land = land; }

            public bool Small { get { return What is PropInfo || What is TreeInfo; } }
            public bool Net { get { return What is NetInfo; } }
        }

        private const NetSegment.Flags Signs = NetSegment.Flags.YieldStart | NetSegment.Flags.YieldEnd | NetSegment.Flags.Untouchable;
        private const NetNode.Flags Lights = NetNode.Flags.TrafficLights | NetNode.Flags.CustomTrafficLights | NetNode.Flags.ForbidLaneConnection;
        /// <summary>What a copy of a building takes along. The last one is used by mods that hide a building.</summary>
        private const Building.Flags Carried = Building.Flags.Completed | Building.Flags.FixedHeight | Building.Flags.Historical | (Building.Flags)0x8000000;
        /// <summary>A copy is an ordinary road, also when the first one belongs to a building or leads out of the map.</summary>
        private const NetNode.Flags Special = NetNode.Flags.Original | NetNode.Flags.Outside | NetNode.Flags.Untouchable | NetNode.Flags.Temporary;

        private static int _outside;

        /// <summary>One end of a road that goes from a node that leaves to one that stays.</summary>
        private class Tie { public Item Road, Gone, Stays; public bool Start; }

        /// <summary>The names of the streets around it.</summary>
        private readonly Names _names = new Names();
        private readonly List<Tie> _ties = new List<Tie>();

        private readonly List<Item> _houses = new List<Item>(), _nodes = new List<Item>(), _small = new List<Item>(), _roads = new List<Item>(), _near = new List<Item>();
        private readonly Dictionary<InstanceID, Item> _known = new Dictionary<InstanceID, Item>();

        /// <summary>How many it holds. Parts of a building are not counted.</summary>
        public int Count { get { return _houses.Count + _nodes.Count + _small.Count + _roads.Count + (_objects == null ? 0 : _objects.Count); } }
        public Vector3 Middle { get; private set; }
        /// <summary>How many could not be made or removed the last time, and what the first of them ran into.</summary>
        public int Failed { get; private set; }
        public string Error { get; private set; }

        // Remembering

        public static Blueprint ToDelete(ICollection<InstanceID> ids) { return new Blueprint(ids, false); }
        public static Blueprint ToCopy(ICollection<InstanceID> ids) { return new Blueprint(ids, true); }

        /// <summary>Those from Procedural Objects. The other thread takes care of them.</summary>
        private Objects.Copied _objects;
        private Vector3 _min = Vector3.one * float.MaxValue, _max = Vector3.one * -float.MaxValue;

        public void Add(Objects.Copied more)
        {
            if (more.Count == 0) return;
            _objects = more;
            more.Around(ref _min, ref _max);
            Middle = (_min + _max) * 0.5f;
        }

        /// <summary>Makes them. Everything else is made by <see cref="Make"/>.</summary>
        public InstanceID[] MakeObjects(Placing p, out int failed) { failed = 0; return _objects == null ? new InstanceID[0] : _objects.Make(p, out failed); }

        /// <summary>A number for something that is not in the city.</summary>
        public static InstanceID Outside() { return new InstanceID { RawData = 0xFF000000u | ((uint)System.Threading.Interlocked.Increment(ref _outside) & 0xFFFFFF) }; }

        private Blueprint() { }

        private Blueprint(ICollection<InstanceID> ids, bool copy)
        {
            ids = new List<InstanceID>(ids).FindAll(delegate(InstanceID id) { return !Objects.Is(id); });
            HashSet<InstanceID> taken = new HashSet<InstanceID>(ids);
            NetNode[] nodes = NetManager.instance.m_nodes.m_buffer;
            NetSegment[] roads = NetManager.instance.m_segments.m_buffer;
            foreach (InstanceID id in ids)
            {
                if (id.Type != InstanceType.Building || !Things.There(id)) continue;
                ushort above = Pillars.Under(id.Building);
                // A node brings its own pillar.
                if (above != 0 && Brings(above, taken, copy)) continue;
                Whole(Things.Whole(id.Building));
                Item pillar;
                if (above != 0 && !copy && _known.TryGetValue(id, out pillar)) pillar.Above = Stay(new InstanceID { NetNode = above });
            }
            HashSet<ushort> n = new HashSet<ushort>(), r = new HashSet<ushort>();
            foreach (InstanceID id in ids)
            {
                if (!Things.There(id) || _known.ContainsKey(id)) continue;
                if (id.Type == InstanceType.NetNode) n.Add(id.NetNode);
                else if (id.Type == InstanceType.NetSegment) r.Add(id.NetSegment);
                else if (id.Type != InstanceType.Building) Small(id);
            }
            List<ushort> joints = new List<ushort>(n);
            foreach (Item h in _houses) { foreach (Item k in h.Nodes) joints.Add(k.Id.NetNode); foreach (Item p in h.Parts) foreach (Item k in p.Nodes) joints.Add(k.Id.NetNode); }
            if (copy)
            {
                foreach (ushort s in r) foreach (ushort k in Ends(s)) if (!Knows(k)) n.Add(k);
                // A road between two things that are copied comes along.
                joints.AddRange(n);
                foreach (ushort k in joints)
                    for (int i = 0; i < 8; i++)
                    {
                        ushort s = nodes[k].GetSegment(i);
                        if (s == 0 || _known.ContainsKey(Road(s)) || !Things.There(Road(s))) continue;
                        if (Array.TrueForAll(Ends(s), delegate(ushort e) { return n.Contains(e) || Knows(e); })) r.Add(s);
                    }
                // A node with no road is nothing.
                n.RemoveWhere(delegate(ushort k) { for (int i = 0; i < 8; i++) if (nodes[k].GetSegment(i) != 0 && r.Contains(nodes[k].GetSegment(i))) return false; return true; });
            }
            else
            {
                // Roads cannot be left without a node to end in. The ones at a building have to be tied to the new one when it comes back.
                foreach (ushort k in joints) for (int i = 0; i < 8; i++) { ushort s = nodes[k].GetSegment(i); if (s != 0 && !_known.ContainsKey(Road(s)) && Things.There(Road(s))) r.Add(s); }
                // And a node cannot be left without a road, unless it belongs to a building that stays.
                foreach (ushort s in r) foreach (ushort k in Ends(s))
                {
                    if (Knows(k) || (nodes[k].m_flags & NetNode.Flags.Untouchable) != 0) continue;
                    bool alone = true;
                    for (int i = 0; i < 8; i++) if (nodes[k].GetSegment(i) != 0 && !r.Contains(nodes[k].GetSegment(i))) alone = false;
                    if (alone) n.Add(k);
                }
            }
            foreach (ushort k in n) _nodes.Add(Node(k));
            // The older of two roads goes first in the game, and the new ones get their numbers in the same order.
            List<ushort> order = new List<ushort>(r);
            order.Sort(delegate(ushort a, ushort b) { int c = roads[a].m_buildIndex.CompareTo(roads[b].m_buildIndex); return c != 0 ? c : a.CompareTo(b); });
            foreach (ushort s in order)
            {
                foreach (ushort k in Ends(s)) if (!Knows(k)) Near(k, r);
                _roads.Add(Segment(s));
            }
            if (!copy) Remember();
            if (Count == 0) return;
            foreach (List<Item> all in new List<Item>[] { _houses, _nodes, _small, _roads }) foreach (Item i in all) { _min = Vector3.Min(_min, i.At); _max = Vector3.Max(_max, i.At); }
            Middle = (_min + _max) * 0.5f;
        }

        /// <summary>Whether a node is among the ones that are taken, or comes along with its roads.</summary>
        private static bool Brings(ushort node, HashSet<InstanceID> taken, bool copy)
        {
            if (taken.Contains(new InstanceID { NetNode = node })) return true;
            int all = 0, with = 0;
            for (int i = 0; i < 8; i++)
            {
                ushort s = NetManager.instance.m_nodes.m_buffer[node].GetSegment(i);
                if (s == 0) continue;
                all++;
                if (taken.Contains(Road(s))) with++;
            }
            return with > 0 && (copy || with == all);
        }

        /// <summary>Remembers what is needed to make nodes one, and two again. The pairs that cannot be made one any more are left out.</summary>
        public static Blueprint ToJoin(List<Pair> pairs)
        {
            Blueprint b = new Blueprint();
            foreach (Pair p in pairs) if (Joints.Fit(p.Gone.NetNode, p.Stays.NetNode) && !b.Knows(p.Gone.NetNode) && !b.Knows(p.Stays.NetNode)) b.Bind(p);
            foreach (Item i in b._near) i.Keeps = true;
            b.Remember();
            return b;
        }

        private void Remember() { foreach (Item i in All) if (i.Id.Type == InstanceType.NetSegment) _names.Add(i.Id.NetSegment); }

        private void Bind(Pair p)
        {
            Item gone = Node(p.Gone.NetNode);
            _nodes.Add(gone);
            Near(p.Stays.NetNode, new HashSet<ushort>());
            for (int i = 0; i < 8; i++)
            {
                ushort s = NetManager.instance.m_nodes.m_buffer[p.Gone.NetNode].GetSegment(i);
                if (s == 0 || !Things.There(Road(s))) continue;
                Item road;
                if (!_known.TryGetValue(Road(s), out road)) road = Beside(s);
                _ties.Add(new Tie { Road = road, Gone = gone, Stays = _known[p.Stays], Start = NetManager.instance.m_segments.m_buffer[s].m_startNode == p.Gone.NetNode });
            }
        }

        private static InstanceID Road(ushort s) { return new InstanceID { NetSegment = s }; }
        private bool Knows(ushort node) { return _known.ContainsKey(new InstanceID { NetNode = node }); }
        private static ushort[] Ends(ushort s) { NetSegment d = NetManager.instance.m_segments.m_buffer[s]; return new ushort[] { d.m_startNode, d.m_endNode }; }

        private Item Know(InstanceID id) { Item i = new Item(id); _known[id] = i; return i; }

        private void Small(InstanceID id)
        {
            Item i = Know(id);
            if (id.Type == InstanceType.Prop)
            {
                PropInstance p = PropManager.instance.m_props.m_buffer[id.Prop];
                i.Fixed = p.FixedHeight; i.Single = p.Single;
                if (Colors.On) i.Color = Colors.Store[id.Prop];
            }
            else { TreeInstance t = TreeManager.instance.m_trees.m_buffer[id.Tree]; i.Fixed = t.FixedHeight; i.Single = t.Single; }
            _small.Add(i);
        }

        private void Whole(ushort building)
        {
            if (_known.ContainsKey(new InstanceID { Building = building })) return;
            Building[] all = BuildingManager.instance.m_buildings.m_buffer;
            Item whole = House(building);
            _houses.Add(whole);
            int n = 0;
            for (ushort b = all[building].m_subBuilding; b != 0 && n++ < all.Length; b = all[b].m_subBuilding) if (!_known.ContainsKey(new InstanceID { Building = b })) whole.Parts.Add(House(b));
            // The roads inside it, when all the nodes are known.
            List<Item> nodes = new List<Item>(whole.Nodes);
            foreach (Item p in whole.Parts) nodes.AddRange(p.Nodes);
            foreach (Item k in nodes)
                for (int i = 0; i < 8; i++)
                {
                    ushort s = NetManager.instance.m_nodes.m_buffer[k.Id.NetNode].GetSegment(i);
                    if (s == 0 || (NetManager.instance.m_segments.m_buffer[s].m_flags & NetSegment.Flags.Untouchable) == 0 || _known.ContainsKey(Road(s)) || !Things.There(Road(s))) continue;
                    if (Array.TrueForAll(Ends(s), Knows)) whole.Roads.Add(Segment(s)); else whole.Tied = true;
                }
        }

        private Item House(ushort b)
        {
            Item i = Know(new InstanceID { Building = b });
            Building d = BuildingManager.instance.m_buildings.m_buffer[b];
            i.Flags = (int)d.m_flags;
            i.Fixed = (d.m_flags & Building.Flags.FixedHeight) != 0;
            i.Length = d.Length; i.Level = d.m_level; i.Rate = d.m_productionRate;
            if ((d.m_flags & Building.Flags.CustomName) != 0) i.Name = InstanceManager.instance.GetName(i.Id);
            foreach (ushort k in Inside(b)) if (!Knows(k)) i.Nodes.Add(Node(k));
            return i;
        }

        /// <summary>A building's own nodes. Stops for buses and the like find their own way.</summary>
        private static List<ushort> Inside(ushort building)
        {
            List<ushort> all = new List<ushort>();
            NetNode[] nodes = NetManager.instance.m_nodes.m_buffer;
            int n = 0;
            for (ushort k = BuildingManager.instance.m_buildings.m_buffer[building].m_netNode; k != 0 && n++ < nodes.Length; k = nodes[k].m_nextBuildingNode)
            {
                if ((nodes[k].m_flags & NetNode.Flags.Created) == 0) break;
                if ((object)nodes[k].Info != null && nodes[k].Info.m_class.m_layer != ItemClass.Layer.PublicTransport) all.Add(k);
            }
            return all;
        }

        private Item Node(ushort k)
        {
            Item i = Know(new InstanceID { NetNode = k });
            NetNode d = NetManager.instance.m_nodes.m_buffer[k];
            i.Flags = (int)d.m_flags;
            i.Elevation = d.m_elevation;
            i.Look = Skins.Of(i.Id);
            InstanceID pillar = new InstanceID { Building = d.m_building };
            if (d.m_building != 0 && Things.There(pillar)) { i.Pillar = new Item(pillar); i.Pillar.Flags = (int)BuildingManager.instance.m_buildings.m_buffer[d.m_building].m_flags; }
            // One that is taken out of a building, and not together with it.
            if ((d.m_flags & NetNode.Flags.Untouchable) == 0) return i;
            ushort owner = NetNode.FindOwnerBuilding(k, 363f);
            InstanceID house = new InstanceID { Building = owner };
            if (owner != 0 && !_known.ContainsKey(house)) i.Owner = Stay(house);
            return i;
        }

        private Item Segment(ushort s)
        {
            Item i = Know(Road(s));
            NetSegment d = NetManager.instance.m_segments.m_buffer[s];
            i.Flags = (int)d.m_flags; i.Flags2 = d.m_flags2;
            i.Start = d.m_startDirection; i.End = d.m_endDirection;
            i.From = _known[new InstanceID { NetNode = d.m_startNode }];
            i.To = _known[new InstanceID { NetNode = d.m_endNode }];
            i.Tree = d.TreeInfo;
            i.Seed = d.m_nameSeed;
            i.Lanes = LanesOf(s);
            i.Blocks = Around.Blocks(s);
            i.Look = Skins.Of(i.Id);
            if ((d.m_flags & NetSegment.Flags.CustomName) != 0) i.Name = InstanceManager.instance.GetName(i.Id);
            return i;
        }

        private Item Stay(InstanceID id)
        {
            Item i = Know(id);
            i.Stays = true;
            _near.Add(i);
            return i;
        }

        /// <summary>
        /// A node that stays, with the roads that stay at it. The rules of a road tell about its whole junction, and TM:PE only gives them back when
        /// it is told where everything in the junction is. With Move It the lanes there lose their connections.
        /// </summary>
        private void Near(ushort k, HashSet<ushort> taken)
        {
            Item node;
            if (!_known.TryGetValue(new InstanceID { NetNode = k }, out node)) node = Stay(new InstanceID { NetNode = k });
            node.Flags = (int)NetManager.instance.m_nodes.m_buffer[k].m_flags;
            node.Stand = new Pillars.Stand(k);
            for (int i = 0; i < 8; i++)
            {
                ushort s = NetManager.instance.m_nodes.m_buffer[k].GetSegment(i);
                if (s == 0 || taken.Contains(s) || _known.ContainsKey(Road(s)) || !Things.There(Road(s))) continue;
                Beside(s);
            }
        }

        /// <summary>A road that stays.</summary>
        private Item Beside(ushort s)
        {
            Item road = Stay(Road(s));
            NetSegment d = NetManager.instance.m_segments.m_buffer[s];
            road.Lanes = LanesOf(s);
            road.Seed = d.m_nameSeed;
            road.Start = d.m_startDirection; road.End = d.m_endDirection;
            road.Blocks = Around.Blocks(s);
            return road;
        }

        private static uint[] LanesOf(ushort s)
        {
            List<uint> all = new List<uint>();
            NetLane[] lanes = NetManager.instance.m_lanes.m_buffer;
            for (uint l = NetManager.instance.m_segments.m_buffer[s].m_lanes; l != 0 && all.Count < 1000; l = lanes[l].m_nextLane) all.Add(l);
            return all.ToArray();
        }

        /// <summary>Everything in it, also the parts of buildings and the pillars.</summary>
        private IEnumerable<Item> All
        {
            get
            {
                foreach (Item h in _houses)
                {
                    foreach (Item i in OfHouse(h)) yield return i;
                    foreach (Item p in h.Parts) foreach (Item i in OfHouse(p)) yield return i;
                    foreach (Item r in h.Roads) yield return r;
                }
                foreach (Item n in _nodes) { yield return n; if (n.Pillar != null) yield return n.Pillar; }
                foreach (Item s in _small) yield return s;
                foreach (Item r in _roads) yield return r;
                foreach (Item n in _near) yield return n;
            }
        }

        private static IEnumerable<Item> OfHouse(Item h)
        {
            yield return h;
            foreach (Item n in h.Nodes) { yield return n; if (n.Pillar != null) yield return n.Pillar; }
        }

        /// <summary>Asks the other mods what they know. Before anything is removed.</summary>
        public void Ask()
        {
            if (Others.Count == 0) return;
            foreach (Item i in All) if (!i.Stays || i.Keeps) i.Answers = Others.Ask(i.Id);
        }

        /// <summary>Something in the city has another number now.</summary>
        public void Swap(Dictionary<uint, uint> now)
        {
            uint to;
            foreach (Item i in All) if (now.TryGetValue(i.Now.RawData, out to)) i.Now = new InstanceID { RawData = to };
            _names.Swap(now);
        }

        // Making

        /// <returns>The new ones. Parts of buildings are not among them.</returns>
        public InstanceID[] Make(Placing p)
        {
            Failed = 0; Error = null;
            foreach (Item i in All) i.Made = i.Stays ? i.Now : InstanceID.Empty;
            // Buildings make their own nodes, and tie them to any other node that lies in the same place. So the others come after.
            Each(_houses, p, MakeHouse);
            Each(_nodes, p, MakeNode);
            Each(_small, p, MakeSmall);
            Each(_roads, p, MakeRoad);
            if (_ties.Count > 0) Part();
            if (p.Same)
            {
                Dictionary<uint, uint> back = new Dictionary<uint, uint>();
                foreach (Item i in All)
                {
                    if (i.Stays || i.Made.IsEmpty) continue;
                    back[i.Now.RawData] = i.Made.RawData;
                    i.Now = i.Made;
                }
                // The game has taken the player's traffic lights away where the junction was too small.
                foreach (Item i in _near)
                {
                    if (!Things.There(i.Now)) continue;
                    if (i.Stand != null) i.Stand.GiveBack(i.Now.NetNode);
                    if (i.Now.Type == InstanceType.NetNode && ((NetNode.Flags)i.Flags & NetNode.Flags.CustomTrafficLights) != 0)
                    {
                        NetNode[] nodes = NetManager.instance.m_nodes.m_buffer;
                        nodes[i.Now.NetNode].m_flags = nodes[i.Now.NetNode].m_flags & ~Lights | (NetNode.Flags)i.Flags & Lights;
                    }
                }
                Colors.Steps.Swap(back);
                _names.GiveBack();
            }
            GiveBack(p.Same ? null : p.Mirror);
            Squares land = new Squares();
            foreach (Item i in All) if (!i.Stays && !i.Made.IsEmpty) Around.Mark(land, i.Made);
            Around.Settle(land);
            List<InstanceID> made = new List<InstanceID>();
            foreach (List<Item> all in new List<Item>[] { _houses, _nodes, _small, _roads }) foreach (Item i in all) if (!i.Made.IsEmpty) made.Add(i.Made);
            return made.ToArray();
        }

        /// <summary>One that fails must not stop the rest.</summary>
        private void Each(List<Item> all, Placing p, Action<Item, Placing> what)
        {
            foreach (Item i in all)
            {
                try { what(i, p); }
                catch (Exception e) { if (Error == null) Error = e.ToString(); }
                if (!i.Made.IsEmpty) continue;
                Failed++;
                // Then the game has said no without a reason. There is only one that is common.
                if (Error == null) Error = "The game did not make " + ((object)i.What == null ? "it" : i.What.name) + ". The city can have as many of its kind as the game allows.";
            }
        }

        private void GiveBack(Mirror? mirror)
        {
            foreach (Item i in All)
            {
                if (i.Stays || i.Made.IsEmpty || i.Look == null) continue;
                try { Skins.Put(i.Made, i.Look); }
                catch (Exception e) { if (Error == null) Error = e.ToString(); }
            }
            if (Others.Count == 0) return;
            // Everything that is tied together has to be in the map before the first of them is told.
            Dictionary<InstanceID, InstanceID> nets = new Dictionary<InstanceID, InstanceID>();
            foreach (Item i in All)
            {
                if (!i.Net || i.Made.IsEmpty) continue;
                nets[i.Id] = i.Made;
                if (i.Lanes == null) continue;
                uint[] now = LanesOf(i.Made.NetSegment);
                for (int l = 0; l < now.Length && l < i.Lanes.Length; l++) nets[new InstanceID { NetLane = i.Lanes[l] }] = new InstanceID { NetLane = now[l] };
            }
            HashSet<Item> inside = new HashSet<Item>();
            if (mirror.HasValue) foreach (Item h in _houses) { inside.UnionWith(h.Nodes); inside.UnionWith(h.Roads); foreach (Item part in h.Parts) inside.UnionWith(part.Nodes); }
            foreach (Item i in All)
            {
                if ((i.Stays && !i.Keeps) || i.Made.IsEmpty || i.Answers == null || !Things.There(i.Made)) continue;
                // Some mods go through the whole map for each thing. With 6,000 props that is 36 million times, and a prop is tied to nothing.
                Dictionary<InstanceID, InstanceID> map = i.Net ? nets : new Dictionary<InstanceID, InstanceID> { { i.Id, i.Made } };
                Vector3 at = i.Small ? Things.At(i.Made) : Vector3.zero;
                if (mirror.HasValue && !inside.Contains(i)) Others.Mirror(i.Made, i.Answers, map, i.Angle, mirror.Value.Angle); else Others.Give(i.Made, i.Answers, map);
                if (i.Small) Keep(i.Made, at);
            }
        }

        /// <summary>
        /// A mod that keeps the exact places of props and trees gives a copy the place of the first one. The copy belongs where the player has put
        /// it, and the game cannot find it again when it is moved like that.
        /// </summary>
        private static void Keep(InstanceID id, Vector3 at)
        {
            if (!Things.There(id) || Things.At(id) == at) return;
            if (id.Type == InstanceType.Prop) { PropManager.instance.m_props.m_buffer[id.Prop].Position = at; PropManager.instance.UpdatePropRenderer(id.Prop, true); }
            else if (id.Type == InstanceType.Tree) { TreeManager.instance.m_trees.m_buffer[id.Tree].Position = at; TreeManager.instance.UpdateTreeRenderer(id.Tree, true); }
        }

        private static uint Next() { return SimulationManager.instance.m_currentBuildIndex++; }

        private static Randomizer Dice(object list, Item i, Placing p) { return p.Same && !Things.There(i.Id) ? Numbers.For(list, i.Id.Index) : new Randomizer(SimulationManager.instance.m_randomizer.ULong64()); }

        private void MakeSmall(Item i, Placing p)
        {
            Vector3 to = p.Place(i.At, i.Land);
            // They lie on the land, unless the player has lifted them.
            bool stay = i.Fixed || (!p.Same && p.Motion.Y != 0f);
            if (!i.Fixed && !p.Same) to.y = TerrainManager.instance.SampleDetailHeight(to) + p.Motion.Y;
            if (i.What is PropInfo)
            {
                PropManager m = PropManager.instance;
                Randomizer dice = Dice(m.m_props, i, p);
                ushort k;
                if (!m.CreateProp(out k, ref dice, (PropInfo)i.What, to, p.Turned(i.Angle), i.Single)) return;
                i.Made = new InstanceID { Prop = k };
                m.m_props.m_buffer[k].FixedHeight = stay;
                m.m_props.m_buffer[k].Position = to;
                if (Colors.On) Colors.Store[k] = i.Color;
                m.UpdatePropRenderer(k, true);
            }
            else
            {
                TreeManager m = TreeManager.instance;
                Randomizer dice = Dice(m.m_trees, i, p);
                uint k;
                if (!m.CreateTree(out k, ref dice, (TreeInfo)i.What, to, i.Single)) return;
                i.Made = new InstanceID { Tree = k };
                m.m_trees.m_buffer[k].FixedHeight = stay;
                m.m_trees.m_buffer[k].Position = to;
                m.UpdateTreeRenderer(k, true);
            }
        }

        private void MakeHouse(Item w, Placing p)
        {
            Building[] all = BuildingManager.instance.m_buildings.m_buffer;
            Vector3 to = p.Place(w.At, w.Land);
            bool up = !p.Same && Mathf.Abs(to.y - w.At.y - (Placing.Land(to) - w.Land)) >= 0.01f;
            if (!Build(w, to, p, up)) return;
            p = p.Of(w.At, w.Angle);
            ushort last = w.Made.Building;
            // Move It makes the parts the building has when it is new. Here it gets the ones it had, where they were.
            foreach (Item part in w.Parts)
            {
                Vector3 at = part.At;
                if (!p.Same) { at = p.Flat(at); at.y += to.y - w.At.y; }
                if (!Build(part, at, p, up)) { Failed++; continue; }
                ushort b = part.Made.Building;
                all[last].m_subBuilding = b;
                all[b].m_parentBuilding = last;
                if (!p.Same) all[b].m_flags |= Building.Flags.Untouchable;
                last = b;
            }
            if (w.Above != null && p.Same && Things.There(w.Above.Now))
            {
                // The game can have made another one in the meantime.
                Pillars.Remove(w.Above.Now.NetNode);
                NetManager.instance.m_nodes.m_buffer[w.Above.Now.NetNode].m_building = w.Made.Building;
            }
            Furnish(w, to, p);
        }

        private static bool Build(Item i, Vector3 to, Placing p, bool up)
        {
            BuildingManager m = BuildingManager.instance;
            Randomizer dice = Dice(m.m_buildings, i, p);
            ushort b;
            bool made;
            using (new Apart((BuildingInfo)i.What)) made = m.CreateBuilding(out b, ref dice, (BuildingInfo)i.What, to, p.Turned(i.Angle), i.Length, SimulationManager.instance.m_currentBuildIndex);
            if (!made) return false;
            Next();
            i.Made = new InstanceID { Building = b };
            if (p.Same)
            {
                m.m_buildings.m_buffer[b].m_flags = (Building.Flags)i.Flags & ~Building.Flags.CustomName;
                m.m_buildings.m_buffer[b].m_level = i.Level;
                m.m_buildings.m_buffer[b].m_productionRate = i.Rate;
                if (i.Name != null) { InstanceManager.instance.SetName(i.Made, i.Name); m.m_buildings.m_buffer[b].m_flags |= Building.Flags.CustomName; }
            }
            else m.m_buildings.m_buffer[b].m_flags |= (Building.Flags)i.Flags & Carried | (up ? Building.Flags.FixedHeight : 0);
            m.RoadCheckNeeded(b);
            return true;
        }

        /// <summary>
        /// The game ties the roads inside a new building to any road that lies in the same place, and can cut that road in two for it. Then the
        /// player's road would go away with the building when it is taken back. So the roads that are there are out of its reach for a moment, and
        /// what fits together is joined afterwards, where it can be taken back.
        /// </summary>
        private class Apart : IDisposable
        {
            private readonly List<ushort> _nodes = new List<ushort>(), _roads = new List<ushort>();

            public Apart(BuildingInfo kind)
            {
                if (kind.m_paths == null || kind.m_paths.Length == 0) return;
                NetNode[] nodes = NetManager.instance.m_nodes.m_buffer;
                NetSegment[] roads = NetManager.instance.m_segments.m_buffer;
                for (int k = 1; k < nodes.Length; k++) if ((nodes[k].m_flags & (NetNode.Flags.Created | NetNode.Flags.Untouchable)) == NetNode.Flags.Created) { nodes[k].m_flags |= NetNode.Flags.Untouchable; _nodes.Add((ushort)k); }
                for (int s = 1; s < roads.Length; s++) if ((roads[s].m_flags & (NetSegment.Flags.Created | NetSegment.Flags.Untouchable)) == NetSegment.Flags.Created) { roads[s].m_flags |= NetSegment.Flags.Untouchable; _roads.Add((ushort)s); }
            }

            public void Dispose()
            {
                foreach (ushort k in _nodes) NetManager.instance.m_nodes.m_buffer[k].m_flags &= ~NetNode.Flags.Untouchable;
                foreach (ushort s in _roads) NetManager.instance.m_segments.m_buffer[s].m_flags &= ~NetSegment.Flags.Untouchable;
            }
        }

        /// <summary>
        /// The game has made the nodes and roads inside a new building. In a copy they are found again among the old ones, and put where those were,
        /// if the player had moved them or taken some of them away. A building that comes back gets its own ones instead, with their old numbers.
        /// </summary>
        private void Furnish(Item w, Vector3 to, Placing p)
        {
            NetNode[] nodes = NetManager.instance.m_nodes.m_buffer;
            NetSegment[] roads = NetManager.instance.m_segments.m_buffer;
            List<Item> houses = new List<Item>(w.Parts);
            houses.Insert(0, w);
            List<ushort> extra = new List<ushort>(), fresh = new List<ushort>();
            foreach (Item h in houses)
            {
                if (h.Made.IsEmpty) continue;
                List<ushort> now = Inside(h.Made.Building);
                fresh.AddRange(now);
                if (p.Same) continue;
                bool inOrder = now.Count == h.Nodes.Count;
                for (int i = 0; inOrder && i < now.Count; i++) inOrder = (object)nodes[now[i]].Info == (object)h.Nodes[i].What;
                for (int i = 0; i < h.Nodes.Count; i++)
                {
                    Item was = h.Nodes[i];
                    Vector3 at = Spot(was.At, w, to, p);
                    int found = inOrder ? i : -1;
                    if (!inOrder)
                    {
                        float nearest = 16f;
                        for (int j = 0; j < now.Count; j++)
                        {
                            float d = (nodes[now[j]].m_position - at).sqrMagnitude;
                            if (now[j] != 0 && (object)nodes[now[j]].Info == (object)was.What && d < nearest) { nearest = d; found = j; }
                        }
                    }
                    if (found < 0)
                    {
                        // The player had moved it far, or another mod had put it there.
                        MakeNode(was, p);
                        if (was.Made.IsEmpty) { Failed++; continue; }
                        NetManager.instance.MoveNode(was.Made.NetNode, at);
                        Join(was.Made.NetNode, h.Made.Building);
                        continue;
                    }
                    ushort k = now[found];
                    if (!inOrder) now[found] = 0;
                    was.Made = new InstanceID { NetNode = k };
                    Vector3 off = nodes[k].m_position - at;
                    if (off.x * off.x + off.z * off.z > 0.01f) NetManager.instance.MoveNode(k, at);
                    if (was.Pillar != null && nodes[k].m_building != 0) was.Pillar.Made = new InstanceID { Building = nodes[k].m_building };
                }
                if (!inOrder) extra.AddRange(now.FindAll(delegate(ushort k) { return k != 0; }));
            }
            if (p.Same) extra = fresh;
            HashSet<ushort> left = new HashSet<ushort>();
            foreach (ushort k in fresh) for (int i = 0; i < 8; i++) { ushort s = nodes[k].GetSegment(i); if (s != 0 && (roads[s].m_flags & NetSegment.Flags.Untouchable) != 0) left.Add(s); }
            if (p.Same)
            {
                Clear(left, extra);
                // In the same order as they were in the list of the building.
                foreach (Item h in houses)
                    for (int i = h.Nodes.Count - 1; i >= 0 && !h.Made.IsEmpty; i--)
                    {
                        MakeNode(h.Nodes[i], p);
                        if (h.Nodes[i].Made.IsEmpty) Failed++; else Join(h.Nodes[i].Made.NetNode, h.Made.Building);
                    }
                foreach (Item r in w.Roads) { MakeRoad(r, p); if (r.Made.IsEmpty) Failed++; }
                return;
            }
            foreach (Item r in w.Roads)
            {
                ushort found = 0;
                foreach (ushort s in left) if (roads[s].m_startNode == r.From.Made.NetNode && roads[s].m_endNode == r.To.Made.NetNode) { found = s; break; }
                if (found == 0)
                {
                    MakeRoad(r, p);
                    if (r.Made.IsEmpty) Failed++; else roads[r.Made.NetSegment].m_flags |= NetSegment.Flags.Untouchable;
                    continue;
                }
                left.Remove(found);
                r.Made = Road(found);
                Vector3 a = p.Way(r.Start), b = p.Way(r.End);
                if ((roads[found].m_startDirection - a).sqrMagnitude + (roads[found].m_endDirection - b).sqrMagnitude > 1e-6f) MoveStep.Point(found, a, b, true);
            }
            // The end of such a road is not in the copy, so the one the game has just made is all there is.
            if (w.Tied) return;
            // What is left was taken away by the player, or stands in another place now.
            Clear(left, extra);
        }

        private static void Clear(ICollection<ushort> roads, ICollection<ushort> nodes)
        {
            foreach (ushort s in roads) NetManager.instance.ReleaseSegment(s, true);
            foreach (ushort k in nodes)
            {
                Leave(k);
                // The game can have taken a node that was there already, with a road of the player's.
                if (NetManager.instance.m_nodes.m_buffer[k].CountSegments() == 0) NetManager.instance.ReleaseNode(k);
                else NetManager.instance.m_nodes.m_buffer[k].m_flags &= ~NetNode.Flags.Untouchable;
            }
        }

        /// <summary>Things in a building keep their places to it, also in height.</summary>
        private static Vector3 Spot(Vector3 at, Item lead, Vector3 to, Placing p)
        {
            if (p.Same) return at;
            at = p.Flat(at);
            at.y += to.y - lead.At.y;
            return at;
        }

        /// <summary>Takes a node out of the list of the building it belongs to. The game does not, and then the building gets the next one with that number.</summary>
        private static void Leave(ushort k)
        {
            ushort owner = NetNode.FindOwnerBuilding(k, 363f);
            if (owner == 0) return;
            NetNode[] nodes = NetManager.instance.m_nodes.m_buffer;
            Building[] all = BuildingManager.instance.m_buildings.m_buffer;
            if (all[owner].m_netNode == k) all[owner].m_netNode = nodes[k].m_nextBuildingNode;
            else
            {
                int n = 0;
                for (ushort i = all[owner].m_netNode; i != 0 && n++ < nodes.Length; i = nodes[i].m_nextBuildingNode)
                    if (nodes[i].m_nextBuildingNode == k) { nodes[i].m_nextBuildingNode = nodes[k].m_nextBuildingNode; break; }
            }
            nodes[k].m_nextBuildingNode = 0;
        }

        /// <summary>Makes a node a part of a building.</summary>
        private static void Join(ushort k, ushort building)
        {
            Building[] all = BuildingManager.instance.m_buildings.m_buffer;
            NetNode[] nodes = NetManager.instance.m_nodes.m_buffer;
            nodes[k].m_nextBuildingNode = all[building].m_netNode;
            all[building].m_netNode = k;
            nodes[k].m_flags |= NetNode.Flags.Untouchable;
        }

        private void MakeNode(Item i, Placing p)
        {
            NetManager m = NetManager.instance;
            NetNode[] nodes = m.m_nodes.m_buffer;
            Randomizer dice = Dice(m.m_nodes, i, p);
            ushort k;
            if (!m.CreateNode(out k, ref dice, (NetInfo)i.What, p.Place(i.At, i.Land), SimulationManager.instance.m_currentBuildIndex)) return;
            Next();
            i.Made = new InstanceID { NetNode = k };
            nodes[k].m_flags = p.Same ? (NetNode.Flags)i.Flags : (NetNode.Flags)i.Flags & ~(Special | NetNode.Flags.Deleted) | NetNode.Flags.Created;
            // The game chooses between low and high pillars by this. Move It leaves it out.
            nodes[k].m_elevation = i.Elevation;
            if (!p.Same) Pillars.Raise(k, i.Elevation, ((NetNode.Flags)i.Flags & NetNode.Flags.OnGround) != 0, p.Place(i.At, i.Land).y - i.At.y - (Placing.Land(p.Flat(i.At)) - i.Land));
            if (p.Same)
            {
                // The same one, with its old number. If there was none, the game decides, as it would have done before.
                if (i.Pillar != null) i.Pillar.Made = Pillars.Make(k, (BuildingInfo)i.Pillar.What, i.Pillar.At, i.Pillar.Angle, i.Pillar.Id.Building, (Building.Flags)i.Pillar.Flags);
                if (i.Owner != null && Things.There(i.Owner.Now)) Join(k, i.Owner.Now.Building);
                else nodes[k].m_flags &= ~NetNode.Flags.Untouchable;
                return;
            }
            nodes[k].CalculateNode(k);
            BuildingInfo pillar;
            float height;
            nodes[k].Info.m_netAI.GetNodeBuilding(k, ref nodes[k], out pillar, out height);
            nodes[k].UpdateBuilding(k, pillar, height);
            if (i.Pillar != null && nodes[k].m_building != 0)
            {
                i.Pillar.Made = new InstanceID { Building = nodes[k].m_building };
                BuildingManager.instance.m_buildings.m_buffer[nodes[k].m_building].m_flags = (Building.Flags)i.Pillar.Flags & ~Building.Flags.Deleted | Building.Flags.Created;
            }
        }

        private void MakeRoad(Item i, Placing p)
        {
            if (!Things.There(i.From.Made) || !Things.There(i.To.Made)) return;
            NetManager m = NetManager.instance;
            uint built = SimulationManager.instance.m_currentBuildIndex;
            Randomizer dice = Dice(m.m_segments, i, p);
            ushort s;
            NetSegment.Flags2 chosen = NetTool.m_zoneGridFlags;
            try
            {
                NetTool.m_zoneGridFlags = Around.Sides(i.Flags2, i.Blocks);
                // What was on the left is on the right.
                if (!p.Same && p.Mirror.HasValue && NetTool.m_zoneGridFlags != NetSegment.Flags2.ZoneBoth && NetTool.m_zoneGridFlags != NetSegment.Flags2.ZoneNone) NetTool.m_zoneGridFlags ^= NetSegment.Flags2.ZoneBoth;
                Vector3 start = p.Way(i.Start), end = p.Way(i.End);
                if (!p.Same && p.Mirror.HasValue)
                {
                    // An end at a station lies where the station has it, and that is not always where the mirror would.
                    Vector3 was = p.Way(i.To.At - i.From.At), now = Things.At(i.To.Made) - Things.At(i.From.Made);
                    if ((now - was).sqrMagnitude > 0.01f) { Motion.Follow(was.x, was.z, now.x, now.z, ref start.x, ref start.z); Motion.Follow(was.x, was.z, now.x, now.z, ref end.x, ref end.z); }
                }
                // Move It finds the way a copy leaves its ends from the point it bends around. A road shaped like an S has none, and becomes straight.
                if (!m.CreateSegment(out s, ref dice, (NetInfo)i.What, i.Tree, i.From.Made.NetNode, i.To.Made.NetNode, start, end, built, built, ((NetSegment.Flags)i.Flags & NetSegment.Flags.Invert) != 0)) return;
            }
            finally { NetTool.m_zoneGridFlags = chosen; }
            Next();
            i.Made = Road(s);
            if (p.Same) Marks(i, s);
        }

        /// <summary>What the player had decided about a road, and what it was called.</summary>
        private static void Marks(Item i, ushort s)
        {
            NetSegment[] roads = NetManager.instance.m_segments.m_buffer;
            roads[s].m_flags = roads[s].m_flags & ~Signs | (NetSegment.Flags)i.Flags & Signs;
            roads[s].m_flags2 |= i.Flags2 & (NetSegment.Flags2.Invertible | NetSegment.Flags2.Upgradeable);
            roads[s].m_nameSeed = i.Seed;
            if (i.Name != null) { InstanceManager.instance.SetName(i.Made, i.Name); roads[s].m_flags |= NetSegment.Flags.CustomName; }
            Around.Paint(s, i.Blocks);
        }

        // Joining

        /// <summary>
        /// Makes the nodes one. The roads keep their numbers and their lanes, so that nothing the other mods know about them is lost. Only the node
        /// that is not needed any more leaves the city.
        /// </summary>
        public void Join()
        {
            NetManager m = NetManager.instance;
            Dictionary<Item, Vector3> lines = new Dictionary<Item, Vector3>();
            foreach (Tie t in _ties) lines[t.Road] = Line(t.Road);
            // In the same place first. Then the roads stay in the right squares of the map when they change from one to the other.
            foreach (Tie t in _ties) if (Things.At(t.Gone.Now) != Things.At(t.Stays.Now)) m.MoveNode(t.Gone.Now.NetNode, Things.At(t.Stays.Now));
            foreach (Tie t in _ties) Give(t, t.Gone.Now.NetNode, t.Stays.Now.NetNode);
            foreach (KeyValuePair<Item, Vector3> l in lines)
            {
                Vector3 a = l.Key.Start, b = l.Key.End, now = Line(l.Key), was = l.Value;
                bool same = (now - was).sqrMagnitude < 1e-6f;
                if (!same) { Motion.Follow(was.x, was.z, now.x, now.z, ref a.x, ref a.z); Motion.Follow(was.x, was.z, now.x, now.z, ref b.x, ref b.z); }
                MoveStep.Point(l.Key.Now.NetSegment, a, b, same);
                if (!same) Around.Zones(l.Key.Now.NetSegment);
            }
            Remove();
        }

        /// <summary>The nodes are two again.</summary>
        private void Part()
        {
            NetManager m = NetManager.instance;
            HashSet<Item> roads = new HashSet<Item>();
            foreach (Tie t in _ties)
            {
                if (t.Gone.Made.IsEmpty || !Things.There(t.Stays.Now) || !Things.There(t.Road.Now)) continue;
                roads.Add(t.Road);
                if (Things.At(t.Gone.Made) != Things.At(t.Stays.Now)) m.MoveNode(t.Gone.Made.NetNode, Things.At(t.Stays.Now));
                Give(t, t.Stays.Now.NetNode, t.Gone.Made.NetNode);
            }
            foreach (Item n in _nodes) if (!n.Made.IsEmpty && Things.At(n.Made) != n.At) m.MoveNode(n.Made.NetNode, n.At);
            foreach (Item r in roads)
            {
                ushort s = r.Now.NetSegment;
                MoveStep.Point(s, r.Start, r.End, true);
                ZoneBlock[] now = Around.Blocks(s);
                bool moved = false;
                for (int i = 0; i < 4; i++) if (now[i].m_position != r.Blocks[i].m_position) moved = true;
                if (moved) Around.Zones(s);
                Around.Paint(s, r.Blocks);
            }
        }

        private static Vector3 Line(Item road)
        {
            NetSegment s = NetManager.instance.m_segments.m_buffer[road.Now.NetSegment];
            return NetManager.instance.m_nodes.m_buffer[s.m_endNode].m_position - NetManager.instance.m_nodes.m_buffer[s.m_startNode].m_position;
        }

        /// <summary>Gives the end of a road from one node to another in the same place.</summary>
        private static void Give(Tie t, ushort from, ushort to)
        {
            NetManager m = NetManager.instance;
            ushort s = t.Road.Now.NetSegment;
            if ((t.Start ? m.m_segments.m_buffer[s].m_startNode : m.m_segments.m_buffer[s].m_endNode) != from) throw new InvalidOperationException("The road " + s + " does not end in the node " + from + ".");
            if (!m.m_nodes.m_buffer[to].AddSegment(s)) throw new InvalidOperationException("The node " + to + " has no room for the road " + s + ".");
            m.m_nodes.m_buffer[from].RemoveSegment(s);
            if (t.Start) m.m_segments.m_buffer[s].m_startNode = to; else m.m_segments.m_buffer[s].m_endNode = to;
            m.UpdateSegment(s);
            m.UpdateNode(from);
            m.UpdateNode(to);
        }

        /// <summary>The nodes that were made the last time.</summary>
        public List<Joints.Moved> MadeNodes()
        {
            List<Joints.Moved> all = new List<Joints.Moved>();
            foreach (Item i in All) if (!i.Stays && i.Made.Type == InstanceType.NetNode) all.Add(new Joints.Moved { Node = i.Made.NetNode, IsNew = true });
            return all;
        }

        /// <summary>What can be caught by something in the city while it hangs under the mouse.</summary>
        public List<Snapper.Spot> Spots()
        {
            List<Snapper.Spot> all = new List<Snapper.Spot>();
            Dictionary<Item, int> roads = new Dictionary<Item, int>();
            List<Item> nets = new List<Item>(_roads);
            foreach (Item h in _houses) nets.AddRange(h.Roads);
            foreach (Item r in nets) foreach (Item n in new Item[] { r.From, r.To }) { int had; roads.TryGetValue(n, out had); roads[n] = had + 1; }
            foreach (Item n in _nodes) all.Add(Spot(n, null, roads));
            foreach (Item h in _houses)
            {
                Snapper.Spot lead = new Snapper.Spot { What = h.What, At = h.At, Land = h.Land, Angle = h.Angle, Length = h.Length, Width = ((BuildingInfo)h.What).m_cellWidth };
                all.Add(lead);
                foreach (Item n in h.Nodes) all.Add(Spot(n, lead, roads));
                foreach (Item part in h.Parts) foreach (Item n in part.Nodes) all.Add(Spot(n, lead, roads));
            }
            return all;
        }

        private static Snapper.Spot Spot(Item n, Snapper.Spot lead, Dictionary<Item, int> roads)
        {
            int all;
            roads.TryGetValue(n, out all);
            return new Snapper.Spot { What = n.What, At = n.At, Land = n.Land, Lead = lead, Roads = all, Bound = lead != null, Deep = ((NetNode.Flags)n.Flags & NetNode.Flags.Underground) != 0 };
        }

        // Removing

        public void Remove()
        {
            Failed = 0; Error = null;
            Squares land = new Squares();
            Dictionary<uint, uint> gone = new Dictionary<uint, uint>();
            foreach (Item i in All)
            {
                i.Made = InstanceID.Empty;
                if (i.Stays || !Things.There(i.Now)) continue;
                Around.Mark(land, i.Now);
                i.Made = i.Now;
                gone[i.Made.RawData] = Outside().RawData;
            }
            // From now on the history knows them by numbers that nothing else can get while they are away.
            foreach (Item i in All) { uint to; if (!i.Stays && gone.TryGetValue(i.Now.RawData, out to)) i.Now = new InstanceID { RawData = to }; }
            Colors.Steps.Swap(gone);
            foreach (Item i in _roads) Release(i);
            foreach (Item i in _nodes) { if (i.Owner != null) Leave(i.Made.NetNode); Release(i); }
            foreach (Item i in _small) Release(i);
            // They take their parts, nodes and roads with them.
            foreach (Item i in _houses)
            {
                if (i.Above != null && Things.There(i.Above.Now) && NetManager.instance.m_nodes.m_buffer[i.Above.Now.NetNode].m_building == i.Made.Building) NetManager.instance.m_nodes.m_buffer[i.Above.Now.NetNode].m_building = 0;
                Release(i);
            }
            Around.Settle(land);
        }

        private void Release(Item i)
        {
            if (i.Made.IsEmpty) return;
            try
            {
                switch (i.Made.Type)
                {
                    case InstanceType.NetSegment: NetManager.instance.ReleaseSegment(i.Made.NetSegment, true); break;
                    case InstanceType.NetNode: NetManager.instance.ReleaseNode(i.Made.NetNode); break;
                    case InstanceType.Prop: if (Colors.On) Colors.Store[i.Made.Prop] = Shade.None; PropManager.instance.ReleaseProp(i.Made.Prop); break;
                    case InstanceType.Tree: TreeManager.instance.ReleaseTree(i.Made.Tree); break;
                    case InstanceType.Building: BuildingManager.instance.ReleaseBuilding(i.Made.Building); break;
                }
            }
            catch (Exception e) { Failed++; if (Error == null) Error = e.ToString(); }
        }

        // Drawing it where it would be placed

        private delegate void DrawsRoad(NetInfo info, NetSegment.Flags flags, NetSegment.Flags2 flags2, Vector3 start, Vector3 end, Vector3 startWay, Vector3 endWay, bool smoothStart, bool smoothEnd);
        private static DrawsRoad _road;
        private static bool _looked;

        private static bool Seen(RenderManager.CameraInfo camera, Item i, Vector3 at)
        {
            float r = i.Net ? (i.From.At - i.To.At).magnitude : Things.Reach(i.Id, i.What);
            return camera.Intersect(at, r + 8f);
        }

        private static bool Smooth(Item node) { return ((NetNode.Flags)node.Flags & NetNode.Flags.Middle) != 0; }

        /// <param name="most">No more than this many, for a camera that sees everything.</param>
        public void Draw(RenderManager.CameraInfo camera, Placing p, Color color, bool frames, int most)
        {
            int n = 0;
            foreach (Item i in _houses)
            {
                Vector3 to = p.Place(i.At, i.Land);
                if (n >= most || !Seen(camera, i, to)) continue;
                n++;
                House(camera, i, to, p, color, frames, false);
                Placing inside = p.Of(i.At, i.Angle);
                foreach (Item part in i.Parts) House(camera, part, Spot(part.At, i, to, inside), inside, color, frames, true);
            }
            foreach (Item i in _roads)
            {
                Vector3 at = p.Place(i.At, i.Land);
                if (n >= most || !Seen(camera, i, at)) continue;
                n++;
                Vector3 a = End(i.From, p), d = End(i.To, p), start = p.Way(i.Start), end = p.Way(i.End);
                NetInfo info = (NetInfo)i.What;
                if (frames)
                {
                    Bezier3 line = new Bezier3 { a = a, d = d };
                    NetSegment.CalculateMiddlePoints(a, start, d, end, Smooth(i.From), Smooth(i.To), out line.b, out line.c);
                    RenderManager.instance.OverlayEffect.DrawBezier(camera, color, line, info.m_halfWidth * 4f / 3f, 100000f, -100000f, -1f, 1280f, false, true);
                    continue;
                }
                if (!_looked)
                {
                    _looked = true;
                    System.Reflection.MethodInfo m = typeof(NetTool).GetMethod("RenderSegment", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
                    _road = m == null ? null : (DrawsRoad)Delegate.CreateDelegate(typeof(DrawsRoad), m, false);
                }
                if (_road != null) _road(info, NetSegment.Flags.All, NetSegment.Flags2.None, a, d, start, -end, Smooth(i.From), Smooth(i.To));
            }
            foreach (Item i in _small)
            {
                Vector3 to = p.Place(i.At, i.Land);
                if (n >= most || !Seen(camera, i, to)) continue;
                n++;
                if (!i.Fixed) to.y = TerrainManager.instance.SampleDetailHeight(to) + p.Motion.Y;
                Small(camera, i, to, p, color, frames);
            }
            if (_objects != null) _objects.Draw(camera, p, color, frames, ref n, most);
        }

        private static Vector3 End(Item node, Placing p) { return p.Place(node.At, node.Land); }

        private static void House(RenderManager.CameraInfo camera, Item i, Vector3 to, Placing p, Color color, bool frames, bool part)
        {
            BuildingInfo info = (BuildingInfo)i.What;
            float angle = p.Turned(i.Angle);
            if (frames) { BuildingTool.RenderOverlay(camera, info, i.Length, to, angle, color, part); return; }
            info.m_buildingAI.RenderBuildGeometry(camera, to, angle, 0f);
            BuildingTool.RenderGeometry(camera, info, i.Length, to, angle, part, info.m_color0);
        }

        private static void Small(RenderManager.CameraInfo camera, Item i, Vector3 to, Placing p, Color color, bool frames)
        {
            uint number = i.Id.Index;
            PropInfo prop = i.What as PropInfo;
            if ((object)prop == null)
            {
                TreeInfo tree = (TreeInfo)i.What;
                Randomizer t = new Randomizer(number);
                float size = tree.m_minScale + t.Int32(10000u) * (tree.m_maxScale - tree.m_minScale) * 0.0001f, light = tree.m_minBrightness + t.Int32(10000u) * (tree.m_maxBrightness - tree.m_minBrightness) * 0.0001f;
                if (frames) TreeTool.RenderOverlay(camera, tree, to, size, color); else TreeInstance.RenderInstance(camera, tree, to, size, light, RenderManager.DefaultColorLocation, false);
                return;
            }
            float angle = p.Turned(i.Angle), scale = Things.Scale(number, prop.m_minScale, prop.m_maxScale);
            if (frames) { PropTool.RenderOverlay(camera, prop, to, scale, angle, color); return; }
            Color own = Colors.To(i.Color >= 0 ? i.Color : Colors.Own(prop, number));
            if (!prop.m_requireHeightMap) { PropInstance.RenderInstance(camera, prop, i.Id, to, scale, angle, own, RenderManager.DefaultColorLocation, true); return; }
            Texture heights;
            Vector4 a, b;
            TerrainManager.instance.GetHeightMapping(to, out heights, out a, out b);
            PropInstance.RenderInstance(camera, prop, i.Id, to, scale, angle, own, RenderManager.DefaultColorLocation, true, heights, a, b);
        }
    }
}
