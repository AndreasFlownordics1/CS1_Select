using System;
using System.Collections.Generic;
using System.Threading;
using ColossalFramework;
using UnityEngine;

namespace CS1Select
{
    /// <summary>
    /// Moves, turns and lifts what is selected, and can put it back. Everything is counted from where the things were at the start, so a long
    /// drag does not add up small errors. The changes are made in the simulation, like the game's own. The rules for each kind of thing are
    /// taken from Move It (MIT, Quboid and SamsamTS), where years of fixes lie in them. What is done in another way says why.
    /// </summary>
    public class MoveStep : IStep
    {
        private const Building.Flags Lifted = Building.Flags.FixedHeight;
        private const float Near = 0.01f;

        /// <summary>One thing as it was before the move.</summary>
        private class Was
        {
            public InstanceID Id;
            public PrefabInfo Kind;
            public uint Built;
            public Vector3 At;
            public float Angle;
            /// <summary>The height of the land below it, before anything was built there.</summary>
            public float Land;
            public bool Fixed;
            /// <summary>How many of the next ones are parts of this one and follow it.</summary>
            public int Parts;
            /// <summary>The way a road leaves its two ends, and the line between them.</summary>
            public Vector3 Start, End, Line;
            /// <summary>Where it was put the last time. A prop or a tree that is not there is another one with the same number.</summary>
            public Vector3 Now;
            /// <summary>It has left the city, or could not be moved.</summary>
            public bool Gone;

            /// <summary>A road: the squares along it.</summary>
            public ZoneBlock[] Blocks;

            // A node: how high the game thinks it is over the land.
            public byte Elevation;
            public bool OnGround;

            /// <summary>
            /// It is the pillar of this node. The game can take the pillar and make another one at any time, so it is the place that is
            /// remembered here, and the number is looked up.
            /// </summary>
            public Was Under;
            /// <summary>There was no pillar at the start.</summary>
            public bool None;
            /// <summary>There was room for it at the start. If not, the player has decided that it stands there anyway.</summary>
            public bool Room;
            public uint Number;
            public Building.Flags Marks;

            /// <summary>When things are arranged, each has a way of its own to go.</summary>
            public Motion Own;
            public bool ToLand;
        }

        private InstanceID[] _ids;
        /// <summary>Everything with a place of its own. Parts come right after what they belong to.</summary>
        private readonly List<Was> _all = new List<Was>();
        /// <summary>Selected roads, and roads that only have an end at something that is moved.</summary>
        private readonly List<Was> _roads = new List<Was>(), _tied = new List<Was>();
        private readonly Names _names = new Names();
        private readonly HashSet<InstanceID> _taken = new HashSet<InstanceID>();
        private Vector3 _middle;
        /// <summary>
        /// Those from Procedural Objects, or null. They are moved right away by the thread that draws, and not in the simulation.
        /// </summary>
        private readonly Objects.Moved _objects;
        /// <summary>The ones that cannot turn yet, because the middle is not known.</summary>
        private static readonly List<MoveStep> Late = new List<MoveStep>();

        private readonly object _lock = new object();
        private Motion _next, _wanted;
        private Curve _nextCurve, _wantedCurve, _curve;
        private bool _follow, _waits;
        /// <summary>Everything is on its way back to where it was, or is there.</summary>
        private bool _nextBack, _back;
        /// <summary>How they are arranged, or null. If all are turned as one, only the name of it is used.</summary>
        private readonly Plan _plan;
        private bool _each;
        /// <summary>What something turns around.</summary>
        private Vector3 _pivot;
        /// <summary>The nodes that are moved, by the numbers they have now.</summary>
        private readonly HashSet<ushort> _nodes = new HashSet<ushort>();
        private float _settleAt = -1f;
        private int _failed;
        private string _error;
        private readonly Squares _before = new Squares();

        /// <summary>The ones with something left to do when the mouse rests.</summary>
        private static readonly List<MoveStep> Open = new List<MoveStep>();

        public bool Done { get; private set; }
        public InstanceID[] Ids { get { return _ids; } }
        public Motion Motion { get { return _wanted; } }
        /// <summary>What it turns around: the middle of all the places. Known when the simulation has taken its next step.</summary>
        public Vector3 Middle { get { return _middle; } }
        /// <summary>Everything about it is known, and what can be caught by something can be asked for.</summary>
        public bool Ready { get { return _ready; } }
        private volatile bool _ready;
        /// <summary>For Speed, in milliseconds: remembering it all, all the moves and the longest, and marking the land. Written in the simulation.</summary>
        public double LookTime { get; private set; }
        public double MoveTime { get; private set; }
        public double LongestMove { get; private set; }
        public double LandTime { get; private set; }
        public int Moves { get; private set; }
        /// <summary>How many things could not be moved.</summary>
        public int Failed { get { return _failed; } }
        /// <summary>What the first of them ran into. Read once, for the log.</summary>
        public string TakeError() { string e = _error; _error = null; return e; }

        public string What
        {
            get
            {
                if (_plan != null) return string.Format(_plan.Did, Text.Count(_ids.Length, Text.OneThing, Text.ManyThings));
                Motion m = _wanted;
                bool moved = m.X != 0f || m.Z != 0f, up = m.Y != 0f, turned = m.Angle != 0f;
                string way = moved || (up && turned) ? Text.DidMove : up ? Text.DidLift : turned ? Text.DidTurn : Text.DidMove;
                return string.Format(way, Text.Count(_ids.Length, Text.OneThing, Text.ManyThings));
            }
        }

        public MoveStep(InstanceID[] ids) : this(ids, null, false) { }

        /// <summary>One that arranges things. When it is ready, it knows whether there is anything to do, and Do does it.</summary>
        public MoveStep(InstanceID[] ids, Plan plan, bool follow)
        {
            _ids = ids;
            _plan = plan;
            _follow = follow;
            Done = true;
            _objects = Objects.Moved.Of(ids);
            Queue(delegate { System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew(); Look(); LookTime = clock.Elapsed.TotalMilliseconds; });
        }

        /// <summary>Whether the plan changes anything.</summary>
        public bool Changes { get; private set; }

        /// <summary>
        /// Something in the city has left it, or is back with another number. One that is not the same any more is left out: it had gone before, and
        /// somebody else has its number.
        /// </summary>
        public void Swap(Dictionary<uint, uint> now)
        {
            if (_wantedCurve != null) foreach (bool first in new bool[] { true, false })
            {
                uint to;
                if (!now.TryGetValue((first ? _wantedCurve.First : _wantedCurve.Second).RawData, out to)) continue;
                if (first) _wantedCurve.First = new InstanceID { RawData = to }; else _wantedCurve.Second = new InstanceID { RawData = to };
            }
            _names.Swap(now);
            if (_objects != null) _objects.Swap(now);
            _ids = Array.ConvertAll(_ids, delegate(InstanceID id) { uint to; return now.TryGetValue(id.RawData, out to) ? new InstanceID { RawData = to } : id; });
            foreach (List<Was> all in new List<Was>[] { _all, _roads, _tied })
                foreach (Was w in all)
                {
                    uint to;
                    if (w.Gone || !now.TryGetValue(w.Id.RawData, out to)) continue;
                    if (w.Under == null && Things.There(w.Id) && Things.Built(w.Id) != w.Built) { w.Gone = true; continue; }
                    w.Id = new InstanceID { RawData = to };
                    if (Things.There(w.Id)) w.Built = Things.Built(w.Id);
                }
        }

        // From the window and the mouse

        /// <summary>How far it is from the start now. When the mouse is faster than the simulation, only the newest one counts.</summary>
        /// <param name="curve">The line a node is put on between two others, or null.</param>
        public void Want(Motion motion, bool follow, Curve curve)
        {
            _wanted = motion;
            _wantedCurve = curve;
            Done = true;
            Send(motion, follow, 0.3f, motion.IsNone);
        }

        public void Want(Motion motion, bool follow) { Want(motion, follow, null); }

        /// <summary>The player has let go, and what lies around can be brought in order.</summary>
        public void Rest() { _settleAt = Time.realtimeSinceStartup + 0.1f; }

        public void Do() { Done = true; Send(_wanted, _follow, 0.1f, !_each && _wanted.IsNone); }
        public void Undo() { Done = false; Send(new Motion(), _follow, 0.1f, true); }

        private void Send(Motion motion, bool follow, float rest, bool back)
        {
            _settleAt = Time.realtimeSinceStartup + rest;
            if (_objects != null) Carry(motion, follow, back);
            if (!Open.Contains(this)) Open.Add(this);
            lock (_lock)
            {
                _next = motion;
                _nextCurve = _wantedCurve;
                _nextBack = back;
                _follow = follow;
                if (_waits) return;
                _waits = true;
            }
            Queue(delegate
            {
                Motion m;
                bool f;
                lock (_lock) { m = _next; f = _follow; _curve = _nextCurve; _back = _nextBack; _waits = false; }
                System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
                Move(m, f);
                double took = clock.Elapsed.TotalMilliseconds;
                MoveTime += took; LongestMove = Math.Max(LongestMove, took); Moves++;
            });
        }

        private void Carry(Motion m, bool follow, bool back)
        {
            Late.Remove(this);
            if (m.Angle != 0f && !back && !_each && !_ready) { Late.Add(this); return; }
            try { _objects.Put(m, follow, _middle, back, _each); }
            catch (Exception e) { Blame(e); }
        }

        /// <summary>Some objects are not where they have to be yet.</summary>
        public static bool Waits { get { return Late.Count > 0; } }

        /// <summary>Turns the objects that had to wait.</summary>
        public static void Catch() { foreach (MoveStep s in Late.FindAll(delegate(MoveStep x) { return x._ready; })) s.Carry(s._wanted, s._follow, false); }

        /// <summary>When the city closes.</summary>
        public static void Forget() { Late.Clear(); }

        /// <summary>
        /// Land, zones, power and water are heavy to work out again. Move It does it all the time with a large selection. Here it waits until the
        /// mouse has rested for a moment. Asked for in every frame.
        /// </summary>
        public static void Tick(bool now)
        {
            Names.Tick();
            Catch();
            // The oldest first. When several are taken back in a row, the last of them knows how it was in the beginning.
            for (int i = 0; i < Open.Count; i++)
            {
                if (!now && Time.realtimeSinceStartup < Open[i]._settleAt) continue;
                MoveStep s = Open[i];
                Open.RemoveAt(i--);
                s.Queue(delegate { System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew(); s.Settle(); s.LandTime = clock.Elapsed.TotalMilliseconds; });
            }
        }

        private void Queue(System.Action what)
        {
            SimulationManager.instance.AddAction(delegate { try { Names.Again(); what(); } catch (Exception e) { Blame(e); } });
        }

        private void Blame(Exception e) { _failed++; if (_error == null) _error = e.ToString(); }

        // Remembering. From here on everything runs in the simulation.

        private void Look()
        {
            List<InstanceID> nodes = _plan != null && _plan.Ends ? RoadEnds() : new List<InstanceID>();
            nodes.AddRange(_ids);
            // A pillar goes with its node, also when it is selected by itself.
            HashSet<ushort> pillars = new HashSet<ushort>();
            foreach (InstanceID id in nodes) if (id.Type == InstanceType.NetNode && Things.There(id)) pillars.Add(NetManager.instance.m_nodes.m_buffer[id.NetNode].m_building);
            // Large things first, so that a part that is also selected by itself is not moved twice.
            foreach (InstanceID id in _ids) if (id.Type == InstanceType.Building && Things.There(id) && !pillars.Contains(id.Building)) House(id);
            foreach (InstanceID id in nodes) if (id.Type == InstanceType.NetNode && Things.There(id)) Node(id);
            foreach (InstanceID id in _ids) if ((id.Type == InstanceType.Prop || id.Type == InstanceType.Tree) && Things.There(id)) Add(id);
            foreach (InstanceID id in _ids) if (id.Type == InstanceType.NetSegment && Things.There(id) && _taken.Add(id)) _roads.Add(Road(id));
            foreach (Was w in _all)
            {
                if (w.Id.Type != InstanceType.NetNode) continue;
                for (int i = 0; i < 8; i++)
                {
                    InstanceID road = new InstanceID { NetSegment = NetManager.instance.m_nodes.m_buffer[w.Id.NetNode].GetSegment(i) };
                    if (road.NetSegment != 0 && Things.There(road) && _taken.Add(road)) _tied.Add(Road(road));
                }
            }
            Vector3 min = Vector3.one * float.MaxValue, max = -min;
            for (int i = 0; i < _all.Count; i += 1 + _all[i].Parts) { min = Vector3.Min(min, _all[i].At); max = Vector3.Max(max, _all[i].At); }
            foreach (Was w in _roads) { min = Vector3.Min(min, w.At); max = Vector3.Max(max, w.At); }
            if (_objects != null) _objects.Around(ref min, ref max);
            if (_all.Count + _roads.Count > 0 || _objects != null) _middle = (min + max) * 0.5f;
            foreach (Was w in _roads) _names.Add(w.Id.NetSegment);
            foreach (Was w in _tied) _names.Add(w.Id.NetSegment);
            Mark(_before);
            if (_plan != null) Arranged();
            _ready = true;
        }

        /// <summary>The nodes at the ends of the selected roads, when no node is selected. Those of a station stay with it.</summary>
        private List<InstanceID> RoadEnds()
        {
            HashSet<InstanceID> all = new HashSet<InstanceID>();
            foreach (InstanceID id in _ids)
            {
                if (id.Type == InstanceType.NetNode) return new List<InstanceID>();
                if (id.Type != InstanceType.NetSegment || !Things.There(id)) continue;
                NetSegment s = NetManager.instance.m_segments.m_buffer[id.NetSegment];
                foreach (ushort k in new ushort[] { s.m_startNode, s.m_endNode }) if ((NetManager.instance.m_nodes.m_buffer[k].m_flags & NetNode.Flags.Untouchable) == 0) all.Add(new InstanceID { NetNode = k });
            }
            return new List<InstanceID>(all);
        }

        /// <summary>Lets the plan find out where everything goes.</summary>
        private void Arranged()
        {
            List<Placed> all = new List<Placed>();
            List<Was> own = new List<Was>();
            for (int i = 0; i < _all.Count; i += 1 + _all[i].Parts)
            {
                Was w = _all[i];
                if (_plan.Surface && w.Id.Type == InstanceType.NetNode && (NetManager.instance.m_nodes.m_buffer[w.Id.NetNode].m_flags & NetNode.Flags.Underground) != 0) continue;
                Placed p = new Placed { Id = w.Id.RawData, X = w.At.x, Y = w.At.y, Z = w.At.z, Angle = w.Angle, Turns = w.Id.Type == InstanceType.Building || w.Id.Type == InstanceType.Prop, Lifted = w.Fixed || w.Id.Type == InstanceType.NetNode, Land = w.Land };
                if (w.Id.Type == InstanceType.NetNode) { p.Roads = Ways(w.Id.NetNode); p.Land = TerrainManager.instance.SampleRawHeightSmooth(w.At); }
                all.Add(p);
                own.Add(w);
            }
            List<Placed> objects = _objects == null ? new List<Placed>() : _objects.Places();
            all.AddRange(objects);
            _plan.Make(all);
            if (_plan.Whole.HasValue) { _wanted = _plan.Whole.Value; Changes = !_wanted.IsNone; return; }
            _each = true;
            if (_objects != null) _objects.Arrange(objects);
            for (int i = 0; i < all.Count; i++)
            {
                if (i < own.Count) { own[i].Own = all[i].By; own[i].ToLand = all[i].ToLand; }
                Changes = Changes || all[i].ToLand || !all[i].By.IsNone;
            }
        }

        private static List<Placed.Way> Ways(ushort node)
        {
            List<Placed.Way> all = new List<Placed.Way>();
            NetNode[] nodes = NetManager.instance.m_nodes.m_buffer;
            for (int i = 0; i < 8; i++)
            {
                ushort s = nodes[node].GetSegment(i);
                if (s == 0) continue;
                ushort to = Joints.Other(s, node);
                Vector3 at = nodes[to].m_position;
                all.Add(new Placed.Way { To = new InstanceID { NetNode = to }.RawData, X = at.x, Y = at.y, Z = at.z, Long = Around.Along(s) });
            }
            return all;
        }

        /// <summary>What can be caught by something else in the city. Only when it is ready.</summary>
        public List<Snapper.Spot> Spots()
        {
            List<Snapper.Spot> all = new List<Snapper.Spot>();
            Snapper.Spot lead = null;
            int parts = 0;
            for (int i = 0; i < _all.Count; i++)
            {
                Was w = _all[i];
                bool first = parts-- <= 0;
                if (first) { parts = w.Parts; lead = null; }
                if (w.Under != null || !(w.Kind is NetInfo || (w.Kind is BuildingInfo && first))) continue;
                Snapper.Spot s = new Snapper.Spot { What = w.Kind, At = w.At, Land = w.Land, Angle = w.Angle, Lead = lead };
                if (w.Kind is NetInfo)
                {
                    NetNode n = NetManager.instance.m_nodes.m_buffer[w.Id.NetNode];
                    s.Node = w.Id.NetNode; s.Roads = n.CountSegments(); s.Bound = Joints.IsBound(s.Node); s.Deep = (n.m_flags & NetNode.Flags.Underground) != 0;
                }
                else { Building b = BuildingManager.instance.m_buildings.m_buffer[w.Id.Building]; s.Length = b.Length; s.Width = b.Width; }
                if (first) lead = s;
                all.Add(s);
            }
            return all;
        }

        /// <summary>The nodes that have been moved so close to others that they become one. In the simulation.</summary>
        public List<Pair> Pairs()
        {
            List<Joints.Moved> moved = new List<Joints.Moved>();
            foreach (Was w in _all) if (!w.Gone && w.Id.Type == InstanceType.NetNode) moved.Add(new Joints.Moved { Node = w.Id.NetNode, From = w.At });
            return Joints.Find(moved);
        }

        private Was Add(InstanceID id)
        {
            if (!_taken.Add(id)) return null;
            Was w = new Was { Id = id, Kind = Things.What(id), Built = Things.Built(id), At = Things.At(id), Angle = Things.Angle(id) };
            w.Now = w.At;
            w.Land = TerrainManager.instance.SampleOriginalRawHeightSmooth(w.At);
            w.Fixed = IsFixed(id);
            if (id.Type == InstanceType.NetNode)
            {
                NetNode n = NetManager.instance.m_nodes.m_buffer[id.NetNode];
                w.Elevation = n.m_elevation;
                w.OnGround = (n.m_flags & NetNode.Flags.OnGround) != 0;
            }
            _all.Add(w);
            return w;
        }

        private void House(InstanceID id)
        {
            Building[] buildings = BuildingManager.instance.m_buildings.m_buffer;
            int from = _all.Count, n = 0;
            Was whole = Add(id);
            if (whole == null) return;
            for (ushort b = id.Building; b != 0 && n++ < buildings.Length; b = buildings[b].m_subBuilding)
            {
                if (b != id.Building && Add(new InstanceID { Building = b }) == null) continue;
                NodesOf(b);
            }
            whole.Parts = _all.Count - from - 1;
        }

        private void NodesOf(ushort building)
        {
            NetNode[] nodes = NetManager.instance.m_nodes.m_buffer;
            int n = 0;
            for (ushort k = BuildingManager.instance.m_buildings.m_buffer[building].m_netNode; k != 0 && n++ < nodes.Length; k = nodes[k].m_nextBuildingNode)
            {
                if ((nodes[k].m_flags & NetNode.Flags.Created) == 0) break;
                // Stops for buses and the like find their own way.
                if ((object)nodes[k].Info == null || nodes[k].Info.m_class.m_layer == ItemClass.Layer.PublicTransport) continue;
                Was w = Add(new InstanceID { NetNode = k });
                if (w != null) Pillar(w);
            }
        }

        private void Node(InstanceID id)
        {
            int from = _all.Count;
            Was w = Add(id);
            if (w == null) return;
            Pillar(w);
            w.Parts = _all.Count - from - 1;
        }

        private void Pillar(Was node)
        {
            InstanceID id = new InstanceID { Building = NetManager.instance.m_nodes.m_buffer[node.Id.NetNode].m_building };
            Was w;
            if (id.Building == 0 || !Things.There(id)) _all.Add(w = new Was { At = node.At, Land = node.Land, None = true });
            else
            {
                w = Add(id);
                if (w == null) return;
                w.Number = id.Building;
                w.Marks = BuildingManager.instance.m_buildings.m_buffer[id.Building].m_flags;
                w.Room = Pillars.Room(node.Id.NetNode, (BuildingInfo)w.Kind, w.At, w.Angle);
            }
            w.Fixed = true;
            w.Under = node;
        }

        private static Was Road(InstanceID id)
        {
            NetSegment s = NetManager.instance.m_segments.m_buffer[id.NetSegment];
            NetNode[] nodes = NetManager.instance.m_nodes.m_buffer;
            return new Was { Id = id, Kind = s.Info, Built = Things.Built(id), Blocks = Around.Blocks(id.NetSegment), At = Things.Bend(id.NetSegment), Start = s.m_startDirection, End = s.m_endDirection, Line = nodes[s.m_endNode].m_position - nodes[s.m_startNode].m_position };
        }

        private static bool IsFixed(InstanceID id)
        {
            switch (id.Type)
            {
                case InstanceType.Building: return (BuildingManager.instance.m_buildings.m_buffer[id.Building].m_flags & Lifted) != 0;
                case InstanceType.Prop: return PropManager.instance.m_props.m_buffer[id.Prop].FixedHeight;
                case InstanceType.Tree: return TreeManager.instance.m_trees.m_buffer[id.Tree].FixedHeight;
                default: return false;
            }
        }

        // Moving

        private void Move(Motion m, bool follow)
        {
            _nodes.Clear();
            foreach (Was w in _all) if (w.Id.Type == InstanceType.NetNode) _nodes.Add(w.Id.NetNode);
            for (int i = 0; i < _all.Count; i += 1 + _all[i].Parts)
            {
                // One that fails must not leave the rest behind.
                try { One(i, !_each ? m : _back ? new Motion() : _all[i].Own, follow); }
                catch (Exception e) { Blame(e); _all[i].Gone = true; }
            }
            foreach (Was w in _tied) try { Tied(w, m); } catch (Exception e) { Blame(e); w.Gone = true; }
            foreach (Was w in _roads) try { Bend(w, m); } catch (Exception e) { Blame(e); w.Gone = true; }
            if (_back) _names.GiveBack();
        }

        private static bool Same(Was w)
        {
            if (w.Gone) return false;
            if (w.Under != null)
            {
                if (!Same(w.Under)) return false;
                InstanceID pillar = new InstanceID { Building = NetManager.instance.m_nodes.m_buffer[w.Under.Id.NetNode].m_building };
                if (pillar.Building == 0 || !Things.There(pillar)) return false;
                w.Id = pillar;
                return true;
            }
            PrefabInfo now = Things.What(w.Id);
            bool same = (object)now != null;
            if (w.Id.Type == InstanceType.Prop || w.Id.Type == InstanceType.Tree)
            {
                Vector3 at = Things.At(w.Id);
                same = same && now == w.Kind && Mathf.Abs(at.x - w.Now.x) < 0.3f && Mathf.Abs(at.z - w.Now.z) < 0.3f;
            }
            // A house that has grown is still the same.
            else same = same && Things.Built(w.Id) == w.Built;
            if (!same) w.Gone = true;
            return same;
        }

        private Vector3 Place(Was w, Motion m)
        {
            Vector3 p = w.At;
            m.Take(_pivot.x, _pivot.z, ref p.x, ref p.z);
            return p;
        }

        private void One(int first, Motion m, bool follow)
        {
            Was w = _all[first];
            if (!Same(w)) return;
            _pivot = _each ? w.At : _middle;
            Vector3 to = Place(w, m);
            if (!m.IsNone)
            {
                to.y = w.At.y + m.Y;
                if (follow) to.y += TerrainManager.instance.SampleOriginalRawHeightSmooth(to) - w.Land;
            }
            switch (w.Id.Type)
            {
                case InstanceType.Prop: case InstanceType.Tree: Small(w, to, m, w.ToLand && !_back, _each && !follow && m.Y != 0f); return;
                case InstanceType.Building: Houses(first, to, m); return;
                case InstanceType.NetNode:
                    NetManager.instance.MoveNode(w.Id.NetNode, to);
                    Raise(w, to, m);
                    Houses(first, to, m);
                    return;
            }
        }

        private static void Raise(Was w, Vector3 to, Motion m)
        {
            Pillars.Raise(w.Id.NetNode, w.Elevation, w.OnGround, m.IsNone ? 0f : to.y - w.At.y - (TerrainManager.instance.SampleOriginalRawHeightSmooth(to) - w.Land));
        }

        /// <summary>
        /// Props and trees lie on the land, unless the player has lifted them. Then they are marked, and the game leaves their height alone. Move It
        /// only does that together with another mod.
        /// </summary>
        /// <param name="land">It is laid on the land, also if it was lifted.</param>
        /// <param name="exact">Its height is known, whatever the land is like where it comes to.</param>
        private static void Small(Was w, Vector3 to, Motion m, bool land, bool exact)
        {
            bool stay = !land && (w.Fixed || m.Y != 0f);
            if (land) to.y = TerrainManager.instance.SampleDetailHeight(to);
            else if (!w.Fixed && !m.IsNone && !exact) to.y = TerrainManager.instance.SampleDetailHeight(to) + m.Y;
            if (w.Id.Type == InstanceType.Prop)
            {
                PropInstance[] props = PropManager.instance.m_props.m_buffer;
                ushort p = w.Id.Prop;
                props[p].FixedHeight = stay;
                props[p].Angle = w.Angle + m.Angle;
                PropManager.instance.MoveProp(p, to);
                PropManager.instance.UpdatePropRenderer(p, true);
                w.Now = props[p].Position;
            }
            else
            {
                TreeInstance[] trees = TreeManager.instance.m_trees.m_buffer;
                uint t = w.Id.Tree;
                trees[t].FixedHeight = stay;
                TreeManager.instance.MoveTree(t, to);
                TreeManager.instance.UpdateTreeRenderer(t, true);
                w.Now = trees[t].Position;
            }
        }

        /// <summary>
        /// The buildings among something and its parts, and the nodes that belong to them. All keep their places to each other, also in height.
        /// </summary>
        private void Houses(int first, Vector3 to, Motion m)
        {
            Was lead = _all[first];
            BuildingManager manager = BuildingManager.instance;
            Building[] buildings = manager.m_buildings.m_buffer;
            int end = first + lead.Parts;
            // The game has a second list of buildings, for drawing far away, and finds them in it by where they are. So they have to leave it
            // before they are moved. Move It does not do that, and then others can disappear in the distance.
            for (int i = first; i <= end; i++) if (Same(_all[i]) && _all[i].Id.Type == InstanceType.Building) manager.UpdateBuildingRenderer(_all[i].Id.Building, ref buildings[_all[i].Id.Building], true, true);
            // On its own height over the land, or not. The game puts one that is not back on the ground.
            bool up = Mathf.Abs(to.y - lead.At.y - (TerrainManager.instance.SampleOriginalRawHeightSmooth(to) - lead.Land)) >= Near;
            for (int i = first; i <= end; i++)
            {
                Was w = _all[i];
                if (!Same(w)) continue;
                Vector3 p = to;
                if (i != first) { p = Place(w, m); p.y = m.IsNone ? w.At.y : w.At.y - lead.At.y + to.y; }
                if (w.Id.Type == InstanceType.NetNode) { if (i != first) { NetManager.instance.MoveNode(w.Id.NetNode, p); Raise(w, p, m); } }
                else if (w.Id.Type == InstanceType.Building)
                {
                    ushort b = w.Id.Building;
                    // The game has made this pillar on the way, and knows its height and which way it turns.
                    bool fresh = w.Under != null && (w.None || (object)buildings[b].Info != (object)w.Kind);
                    if (fresh) p.y = buildings[b].m_position.y;
                    // The game works out another height for a building without this mark, right away.
                    buildings[b].m_flags |= Lifted;
                    Leave(b, ref buildings[b]);
                    buildings[b].m_position = p;
                    if (!fresh) buildings[b].m_angle = m.Angle == 0f ? w.Angle : Mathf.Repeat(w.Angle + m.Angle, Mathf.PI * 2f);
                    Enter(b, ref buildings[b]);
                    buildings[b].CalculateBuilding(b);
                    if ((!w.Fixed && (!up || m.IsNone)) || (w.ToLand && !_back)) buildings[b].m_flags &= ~Lifted;
                }
            }
            for (int i = first; i <= end; i++) if (Same(_all[i]) && _all[i].Id.Type == InstanceType.Building) manager.UpdateBuildingRenderer(_all[i].Id.Building, true);
            if (m.IsNone) for (int i = first; i <= end; i++) if (_all[i].Under != null) Back(_all[i]);
        }

        /// <summary>The pillar from the start is there again, and no other.</summary>
        private static void Back(Was w)
        {
            bool any = Same(w);
            if (w.Under.Gone || (any && !w.None && w.Id.Building == w.Number && (object)Things.What(w.Id) == (object)w.Kind)) return;
            if (any) Pillars.Remove(w.Under.Id.NetNode);
            if (!w.None) w.Id = Pillars.Make(w.Under.Id.NetNode, (BuildingInfo)w.Kind, w.At, w.Angle, w.Number, w.Marks);
        }

        private static int Square(Vector3 at) { return Squares.At(at.z) * Squares.Count + Squares.At(at.x); }

        private static void Leave(ushort building, ref Building data)
        {
            ushort[] grid = BuildingManager.instance.m_buildingGrid;
            Building[] all = BuildingManager.instance.m_buildings.m_buffer;
            int square = Square(data.m_position), n = 0;
            while (!Monitor.TryEnter(grid, SimulationManager.SYNCHRONIZE_TIMEOUT)) { }
            try
            {
                ushort last = 0;
                for (ushort b = grid[square]; b != 0 && n++ < all.Length; last = b, b = all[b].m_nextGridBuilding)
                {
                    if (b != building) continue;
                    if (last == 0) grid[square] = data.m_nextGridBuilding; else all[last].m_nextGridBuilding = data.m_nextGridBuilding;
                    break;
                }
                data.m_nextGridBuilding = 0;
            }
            finally { Monitor.Exit(grid); }
        }

        private static void Enter(ushort building, ref Building data)
        {
            ushort[] grid = BuildingManager.instance.m_buildingGrid;
            int square = Square(data.m_position);
            while (!Monitor.TryEnter(grid, SimulationManager.SYNCHRONIZE_TIMEOUT)) { }
            try { data.m_nextGridBuilding = grid[square]; grid[square] = building; }
            finally { Monitor.Exit(grid); }
        }

        /// <summary>
        /// A road that is not selected, but has an end at something that is. It keeps its shape: both ends turn as much as the line between them.
        /// Move It counts from the last step of the drag and not from the start, so there the shape can slip a little.
        /// </summary>
        private void Tied(Was w, Motion m)
        {
            if (!Same(w)) return;
            ushort s = w.Id.NetSegment;
            NetSegment[] roads = NetManager.instance.m_segments.m_buffer;
            NetNode[] nodes = NetManager.instance.m_nodes.m_buffer;
            Vector3 a = w.Start, b = w.End, line = nodes[roads[s].m_endNode].m_position - nodes[roads[s].m_startNode].m_position;
            if (_each && !_back && _plan.Straight && Moved(roads[s].m_startNode) && Moved(roads[s].m_endNode)) { Point(s, line, -line, false); return; }
            if (_each && !_back && line == w.Line) { Point(s, a, b, true); return; }
            Curve c = _back ? null : _curve;
            if (c != null && (w.Id == c.First || w.Id == c.Second))
            {
                // It lies on a line that the player has put it on.
                bool first = w.Id == c.First;
                Vector3 far = first ? c.Start : c.End, near = first ? -c.Through : c.Through;
                bool startsHere = Moved(roads[s].m_startNode);
                Point(s, startsHere ? near : far, startsHere ? far : near, false);
                return;
            }
            if (!_back)
            {
                Motion.Follow(w.Line.x, w.Line.z, line.x, line.z, ref a.x, ref a.z);
                Motion.Follow(w.Line.x, w.Line.z, line.x, line.z, ref b.x, ref b.z);
            }
            Point(s, a, b, _back);
        }

        /// <summary>Whether a node is among the things that are moved.</summary>
        private bool Moved(ushort node) { return _nodes.Contains(node); }

        private void Bend(Was w, Motion m)
        {
            if (!Same(w)) return;
            ushort s = w.Id.NetSegment;
            NetSegment[] roads = NetManager.instance.m_segments.m_buffer;
            // Its ends can go two different ways, and then it is like one that is not selected. Move It moves the point it bends around as far as
            // the one end, and a straight road gets a sharp bend.
            // When both go along, turning with them keeps every shape, also one like an S.
            if (_each || Moved(roads[s].m_startNode) || Moved(roads[s].m_endNode)) { Tied(w, m); return; }
            _pivot = _middle;
            NetNode[] nodes = NetManager.instance.m_nodes.m_buffer;
            if (_back) { Point(s, w.Start, w.End, true); return; }
            if (_curve != null && _curve.Bend.HasValue)
            {
                Vector3 bend = _curve.Bend.Value;
                Point(s, bend - nodes[roads[s].m_startNode].m_position, bend - nodes[roads[s].m_endNode].m_position, false);
                return;
            }
            Vector3 by = Place(w, m) - w.At;
            Point(s, Grab.Out(w.Start, w.Line) + by, Grab.Out(w.End, -w.Line) + by, false);
        }

        internal static void Point(ushort segment, Vector3 start, Vector3 end, bool exact)
        {
            NetManager manager = NetManager.instance;
            NetSegment[] roads = manager.m_segments.m_buffer;
            if (!exact)
            {
                start.y = end.y = 0f;
                // The road has no length in one of its ends. Then the game keeps the way it had.
                if (start.sqrMagnitude < 1e-4f || end.sqrMagnitude < 1e-4f) return;
                start.Normalize();
                end.Normalize();
            }
            roads[segment].m_startDirection = start;
            roads[segment].m_endDirection = end;
            if (!exact)
            {
                roads[segment].m_startDirection = roads[segment].FindDirection(segment, roads[segment].m_startNode);
                roads[segment].m_endDirection = roads[segment].FindDirection(segment, roads[segment].m_endNode);
            }
            manager.UpdateSegmentRenderer(segment, true);
            manager.UpdateNode(roads[segment].m_startNode);
            manager.UpdateNode(roads[segment].m_endNode);
        }

        // Around it

        /// <summary>
        /// A pillar that had room at the start is taken away if it has come to stand in a road or a house. The game makes it again when there is
        /// room. Move It leaves it in the middle of the road.
        /// </summary>
        private void Stand(Was w)
        {
            if (_back || w.None || !w.Room || !Same(w)) return;
            Building b = BuildingManager.instance.m_buildings.m_buffer[w.Id.Building];
            if (!Pillars.Room(w.Under.Id.NetNode, b.Info, b.m_position, b.m_angle)) Pillars.Remove(w.Under.Id.NetNode);
        }

        /// <summary>Marks the land that everything stands on now.</summary>
        private void Mark(Squares squares)
        {
            foreach (List<Was> all in new List<Was>[] { _all, _roads, _tied }) foreach (Was w in all) if (!w.Gone) Around.Mark(squares, w.Id);
        }

        private void Settle()
        {
            foreach (Was w in _all) if (w.Under != null) try { Stand(w); } catch (Exception e) { Blame(e); }
            foreach (List<Was> roads in new List<Was>[] { _roads, _tied })
                foreach (Was w in roads)
                {
                    if (w.Gone) continue;
                    try
                    {
                        Around.Zones(w.Id.NetSegment);
                        // What was painted on the squares is lost when a road gets shorter.
                        if (_back) Around.Paint(w.Id.NetSegment, w.Blocks);
                    }
                    catch (Exception e) { Blame(e); }
                }
            // Only buildings are asked whether they are the same. A later move can have taken the props and trees somewhere else.
            foreach (Was w in _all) if ((w.Under != null || w.Id.Type == InstanceType.Building) && Same(w)) BuildingManager.instance.RoadCheckNeeded(w.Id.Building);
            // Both where it was the last time this was done, and where it is now.
            Squares now = new Squares();
            Mark(now);
            List<Squares.Piece> pieces = now.Take();
            foreach (Squares.Piece p in pieces) _before.Add(p.MinX + 1f, p.MinZ + 1f, p.MaxX - 1f, p.MaxZ - 1f);
            Around.Settle(_before);
            foreach (Squares.Piece p in pieces) _before.Add(p.MinX + 1f, p.MinZ + 1f, p.MaxX - 1f, p.MaxZ - 1f);
        }
    }
}
