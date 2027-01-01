using System.Collections.Generic;
using ColossalFramework.Math;
using UnityEngine;

namespace CS1Select
{
    /// <summary>A node between two others, on the line from one to the other. Its two roads take the shape of the line.</summary>
    public class Curve
    {
        public InstanceID First, Second;
        /// <summary>The way out of the node in the other end of the first road, the way out of the one in the second, and the way through this one.</summary>
        public Vector3 Start, End, Through;
        /// <summary>For a road by itself: the point both its ends turn to.</summary>
        public Vector3? Bend;
    }

    /// <summary>
    /// Finds the place near the mouse where things fit: another node, a line that goes on from the roads around it, the middle of a road, or the
    /// squares for houses. The rules are from Move It (MIT, Quboid and SamsamTS), but in another order: another node comes before everything else,
    /// because that is where roads can become one. Runs in the thread that draws, and only reads.
    /// </summary>
    public class Snapper
    {
        /// <summary>A point that can be caught by something.</summary>
        public class Spot
        {
            /// <summary>Its number, if it is a node in the city, and not one of a copy.</summary>
            public ushort Node;
            public PrefabInfo What;
            public Vector3 At;
            public float Land, Angle;
            /// <summary>The building it is a part of. It keeps its height to it.</summary>
            public Spot Lead;
            public int Roads, Length, Width;
            public bool Bound, Deep;
        }

        /// <summary>Looking for more of them takes longer, and nobody can see which one it was.</summary>
        private const int Most = 256, MostRoads = 16;
        private const float GridReach = 16f;

        private readonly List<Spot> _nodes, _houses;
        private readonly Vector3 _middle;
        private readonly HashSet<ushort> _ownNodes = new HashSet<ushort>(), _ownRoads = new HashSet<ushort>();
        private readonly ushort _road;
        /// <summary>Where that point was at the start.</summary>
        private readonly Vector3 _bend;
        private readonly bool _copy;
        private readonly ushort[] _near = new ushort[16];

        // What was found the last time
        private Vector3 _by;
        private float _best;
        private ushort _caught;
        private Spot _catcher;

        /// <summary>As in Placing.</summary>
        public float Lift;
        /// <summary>The nodes in the city that something would become one with.</summary>
        public readonly List<ushort> Joins = new List<ushort>();
        /// <summary>The line it has been caught by, for drawing.</summary>
        public Bezier3? Guide { get; private set; }
        public Curve Curve { get; private set; }
        /// <summary>Something has caught it.</summary>
        public bool Caught { get; private set; }

        /// <param name="grab">Where the player holds it. The nearest points count when there are too many.</param>
        /// <param name="road">When only a road is moved: its number. It is held in the point it bends around.</param>
        /// <param name="bend">Where that point was at the start.</param>
        public Snapper(List<Spot> spots, Vector3 middle, Vector3 grab, bool copy, ushort road, Vector3 bend)
        {
            _middle = middle; _copy = copy; _road = road; _bend = bend;
            _nodes = spots.FindAll(delegate(Spot s) { return s.What is NetInfo; });
            _houses = spots.FindAll(delegate(Spot s) { return s.What is BuildingInfo && s.Lead == null; });
            NetManager net = NetManager.instance;
            foreach (Spot s in _nodes)
            {
                if (s.Node == 0) continue;
                _ownNodes.Add(s.Node);
                for (int i = 0; i < 8; i++) { ushort r = net.m_nodes.m_buffer[s.Node].GetSegment(i); if (r != 0) _ownRoads.Add(r); }
            }
            // The open ends first. They are what the player wants to put somewhere.
            foreach (List<Spot> all in new List<Spot>[] { _nodes, _houses })
            {
                if (all.Count < 2) continue;
                List<KeyValuePair<float, Spot>> order = all.ConvertAll(delegate(Spot s) { return new KeyValuePair<float, Spot>((s.At - grab).sqrMagnitude + (s.Roads == 1 ? 0f : 1e9f), s); });
                order.Sort(delegate(KeyValuePair<float, Spot> a, KeyValuePair<float, Spot> b) { return a.Key.CompareTo(b.Key); });
                all.Clear();
                for (int i = 0; i < order.Count && i < Most; i++) all.Add(order[i].Value);
            }
        }

        private static NetNode[] Nodes { get { return NetManager.instance.m_nodes.m_buffer; } }
        private static NetSegment[] Segments { get { return NetManager.instance.m_segments.m_buffer; } }

        private static Vector3 Where(Spot s, Placing p)
        {
            if (s.Lead == null) return p.Place(s.At, s.Land);
            Vector3 at = p.Flat(s.At);
            at.y += p.Place(s.Lead.At, s.Lead.Land).y - s.Lead.At.y;
            return at;
        }

        /// <param name="snap">Whether it may be moved from where the mouse is.</param>
        /// <param name="joins">Whether nodes become one when it is let go.</param>
        public Motion To(Motion m, bool follow, bool snap, bool joins)
        {
            Joins.Clear();
            Guide = null; Curve = null; Caught = false;
            Placing p = new Placing { Middle = _middle, Motion = m, Follow = follow, Lift = Lift };
            if (snap && (_copy || m.X != 0f || m.Z != 0f))
            {
                _best = float.MaxValue; _caught = 0; _catcher = null;
                if (_road != 0) Bend(p);
                else if (!ToNodes(p, true) && !ToNodes(p, false) && !ToLines(p) && !ToRoads(p)) ToGrid(p);
                if (_best < float.MaxValue)
                {
                    Caught = true;
                    m.X += _by.x; m.Z += _by.z;
                    p.Motion = m;
                    if (_road != 0) Curve = new Curve { Bend = p.Flat(_bend) };
                    if (_copy && joins && _caught != 0 && Fits(_catcher, _caught))
                    {
                        // The end of the copy goes to the height of the road it is put on.
                        float up = Nodes[_caught].m_position.y - Where(_catcher, p).y;
                        if (Mathf.Abs(up) < Joints.Near) { m.Y += up; p.Motion = m; }
                    }
                }
            }
            if (joins)
            {
                HashSet<ushort> taken = new HashSet<ushort>();
                foreach (Spot s in _nodes)
                {
                    Spot one = s;
                    ushort k = Joints.Nearest(Where(s, p), Joints.Near, false, delegate(ushort b) { return !taken.Contains(b) && Fits(one, b); });
                    if (k != 0 && taken.Add(k)) Joins.Add(k);
                }
            }
            return m;
        }

        /// <summary>Whether they would become one, if they were in the same place.</summary>
        private bool Fits(Spot s, ushort k)
        {
            if (_copy) return Joints.Fit((NetInfo)s.What, s.Roads, s.Bound, k);
            return !_ownNodes.Contains(k) && !Joints.WasNear(s.At, k) && Joints.Fit(s.Node, k);
        }

        private bool Try(Vector3 at, Vector3 to, float reach)
        {
            float x = to.x - at.x, z = to.z - at.z, far = x * x + z * z;
            if (far >= reach * reach || far >= _best) return false;
            _best = far;
            _by = new Vector3(x, 0f, z);
            return true;
        }

        private static float Reach(NetInfo info) { return info.GetMinNodeDistance() * 0.5f; }

        private bool ToNodes(Placing p, bool fitting)
        {
            const float most = 11.5f;
            foreach (Spot s in _nodes)
            {
                Spot one = s;
                Vector3 at = Where(s, p);
                ushort k = Joints.Nearest(at, most, true, delegate(ushort b)
                {
                    if (fitting ? !Fits(one, b) : _ownNodes.Contains(b)) return false;
                    float reach = Reach(Nodes[b].Info);
                    Vector3 d = Nodes[b].m_position - at;
                    if (d.x * d.x + d.z * d.z >= reach * reach || Deep(b) != one.Deep) return false;
                    // The node in the other end of its own road is not a place to put it.
                    for (int i = 0; i < 8; i++) { ushort r = Nodes[b].GetSegment(i); if (r != 0 && _ownRoads.Contains(r)) return false; }
                    return true;
                });
                if (k != 0 && Try(at, Nodes[k].m_position, most)) { _caught = k; _catcher = s; }
            }
            return _caught != 0;
        }

        private static bool Deep(ushort k) { return (Nodes[k].m_flags & NetNode.Flags.Underground) != 0; }

        // The lines from the roads around it

        private static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }
        private static float Cross(Vector3 a, Vector3 b) { return a.x * b.z - a.z * b.x; }

        /// <summary>The ways out of a node that go on from its other roads.</summary>
        private static List<Vector3> Ways(ushort node, ushort except)
        {
            List<Vector3> all = new List<Vector3>();
            for (int i = 0; i < 8; i++)
            {
                ushort s = Nodes[node].GetSegment(i);
                if (s == 0 || s == except) continue;
                Vector3 way = Flat(-Segments[s].GetDirection(node));
                if (way.sqrMagnitude > 0.01f) all.Add(way.normalized);
            }
            return all;
        }

        private static Bezier3 Straight(Vector3 a, Vector3 d) { return new Bezier3 { a = a, b = Vector3.Lerp(a, d, 1f / 3f), c = Vector3.Lerp(a, d, 2f / 3f), d = d }; }

        private bool ToLines(Placing p)
        {
            if (_copy || _nodes.Count != 1 || _houses.Count > 0) return false;
            ushort own = _nodes[0].Node;
            Vector3 at = Where(_nodes[0], p);
            float reach = Reach((NetInfo)_nodes[0].What);
            List<ushort> roads = new List<ushort>();
            for (int i = 0; i < 8; i++) if (Nodes[own].GetSegment(i) != 0) roads.Add(Nodes[own].GetSegment(i));
            for (int i = 0; i < roads.Count; i++)
                for (int j = i + 1; j < roads.Count; j++)
                {
                    ushort from = Joints.Other(roads[i], own), to = Joints.Other(roads[j], own);
                    Vector3 a = Nodes[from].m_position, d = Nodes[to].m_position, line = Flat(d - a);
                    if (line.sqrMagnitude < 1f) continue;
                    line.Normalize();
                    On(Straight(a, d), at, reach, roads[i], roads[j], line, -line);
                    foreach (Vector3 u in Ways(from, roads[i]))
                        foreach (Vector3 v in Ways(to, roads[j]))
                        {
                            float left = Cross(line, u), right = Cross(line, v);
                            // One bend, and not one to each side or back again.
                            if (Mathf.Abs(left) < 0.001f || Mathf.Abs(right) < 0.001f || left > 0f != right > 0f || Vector3.Dot(line, u) < 0f || Vector3.Dot(line, v) > 0f) continue;
                            Bezier3 b = new Bezier3 { a = a, d = d };
                            NetSegment.CalculateMiddlePoints(a, u, d, v, true, true, out b.b, out b.c);
                            On(b, at, reach, roads[i], roads[j], u, v);
                        }
                }
            foreach (ushort r in roads)
            {
                ushort k = Joints.Other(r, own);
                Vector3 a = Nodes[k].m_position;
                foreach (Vector3 u in Ways(k, r))
                    foreach (Vector3 v in new Vector3[] { u, new Vector3(-u.z, 0f, u.x) })
                    {
                        Vector3 to = a + v * Vector3.Dot(Flat(at - a), v);
                        if (Flat(to - a).sqrMagnitude < 1f || !Try(at, to, reach)) continue;
                        Curve = null;
                        Guide = Straight(a, new Vector3(to.x, at.y, to.z));
                    }
            }
            return _best < float.MaxValue;
        }

        private void On(Bezier3 b, Vector3 at, float reach, ushort first, ushort second, Vector3 start, Vector3 end)
        {
            float t = Closest(b, at);
            // The middle of it is a good place, when it is about there anyway.
            Vector3 half = Flat(b.Position(0.5f) - at);
            if (half.sqrMagnitude < reach * reach * 0.25f) t = 0.5f;
            Vector3 to = b.Position(t);
            // Too close to one of the ends, and there is no road left there.
            if (Flat(to - b.a).magnitude < reach || Flat(to - b.d).magnitude < reach || !Try(at, to, reach)) return;
            Guide = b;
            Curve = new Curve { First = new InstanceID { NetSegment = first }, Second = new InstanceID { NetSegment = second }, Start = start, End = end, Through = Flat(b.Tangent(t)).normalized };
        }

        /// <summary>How far along it the nearest point is, seen from above.</summary>
        private static float Closest(Bezier3 b, Vector3 at)
        {
            float best = float.MaxValue, found = 0f, step = 1f / 32f;
            for (int i = 0; i <= 32; i++) { float d = Flat(b.Position(i * step) - at).sqrMagnitude; if (d < best) { best = d; found = i * step; } }
            for (step *= 0.5f; step > 1e-5f; step *= 0.5f)
                for (int way = -1; way <= 1; way += 2)
                {
                    float t = Mathf.Clamp01(found + way * step), d = Flat(b.Position(t) - at).sqrMagnitude;
                    if (d < best) { best = d; found = t; }
                }
            return found;
        }

        /// <summary>A road by itself: where it goes on smoothly from the roads in its ends, or is straight.</summary>
        private void Bend(Placing p)
        {
            NetSegment s = Segments[_road];
            Vector3 at = p.Flat(_bend), a = Nodes[s.m_startNode].m_position, d = Nodes[s.m_endNode].m_position;
            float reach = Reach(s.Info);
            List<Vector3> us = Ways(s.m_startNode, _road), vs = Ways(s.m_endNode, _road);
            foreach (Vector3 u in us)
                foreach (Vector3 v in vs)
                {
                    float x, y;
                    if (Mathf.Abs(Cross(u, v)) < 0.02f || !Line2.Intersect(VectorUtils.XZ(a), VectorUtils.XZ(a + u), VectorUtils.XZ(d), VectorUtils.XZ(d + v), out x, out y) || x <= 0f || y <= 0f) continue;
                    if (Try(at, a + u * x, reach)) Shape(a, u, d, v);
                }
            if (_best < float.MaxValue) return;
            foreach (Vector3 u in us) Along(a, u, d, at, reach, true);
            foreach (Vector3 v in vs) Along(d, v, a, at, reach, false);
            if (Try(at, (a + d) * 0.5f, reach)) Guide = Straight(a, d);
        }

        private void Along(Vector3 from, Vector3 way, Vector3 other, Vector3 at, float reach, bool start)
        {
            float far = Vector3.Dot(Flat(at - from), way);
            if (far < 1f || !Try(at, from + way * far, reach)) return;
            Vector3 back = Flat(from + way * far - other).normalized;
            if (start) Shape(from, way, other, back); else Shape(other, back, from, way);
        }

        private void Shape(Vector3 a, Vector3 u, Vector3 d, Vector3 v)
        {
            Bezier3 b = new Bezier3 { a = a, d = d };
            NetSegment.CalculateMiddlePoints(a, u, d, v, true, true, out b.b, out b.c);
            Guide = b;
        }

        // The middle of roads, and the squares

        private int Close(Vector3 at)
        {
            int n;
            NetManager.instance.GetClosestSegments(at, _near, out n);
            return n;
        }

        private bool Mine(ushort road) { return _ownRoads.Contains(road) || (Segments[road].m_flags & (NetSegment.Flags.Created | NetSegment.Flags.Deleted)) != NetSegment.Flags.Created || (object)Segments[road].Info == null; }

        private bool ToRoads(Placing p)
        {
            for (int i = 0; i < _nodes.Count && i < MostRoads; i++)
            {
                Vector3 at = Where(_nodes[i], p);
                int n = Close(at);
                for (int j = 0; j < n; j++)
                {
                    if (Mine(_near[j]) || Deep(Segments[_near[j]].m_startNode) != _nodes[i].Deep) continue;
                    Vector3 to, way;
                    Segments[_near[j]].GetClosestPositionAndDirection(at, out to, out way);
                    Try(at, to, Reach(Segments[_near[j]].Info));
                }
            }
            return _best < float.MaxValue;
        }

        private void ToGrid(Placing p)
        {
            ZoneBlock[] blocks = ZoneManager.instance.m_blocks.m_buffer;
            float nearest = GridReach * GridReach;
            ushort found = 0;
            Vector3 point = Vector3.zero;
            bool half = false;
            List<Spot> all = _houses.Count > 0 ? _houses : _nodes;
            for (int i = 0; i < all.Count && i < MostRoads; i++)
            {
                Vector3 at = Where(all[i], p);
                NetInfo net = all[i].What as NetInfo;
                if ((object)net == null) at = Front(at, p.Turned(all[i].Angle), all[i].Length, all[i].Width);
                int n = Close(at);
                for (int j = 0; j < n; j++)
                {
                    if (Mine(_near[j])) continue;
                    ushort block = 0;
                    float before = nearest;
                    Segments[_near[j]].GetClosestZoneBlock(at, ref nearest, ref block);
                    if (block == 0 || nearest >= before) continue;
                    found = block; point = at; half = (object)net != null && net.m_halfWidth <= 4f;
                }
            }
            if (found == 0) return;
            Try(point, InSquares(point, blocks[found].m_position, blocks[found].m_angle, half), GridReach);
        }

        /// <summary>The middle of the side that faces the street, at the corner of a square.</summary>
        private static Vector3 Front(Vector3 at, float angle, int length, int width)
        {
            float x = width % 2 != 0 ? 4f : 0f, z = length * 4f, c = Mathf.Cos(angle), s = Mathf.Sin(angle);
            return at + new Vector3(c * x - s * z, 0f, s * x + c * z);
        }

        private static Vector3 InSquares(Vector3 at, Vector3 from, float angle, bool half)
        {
            Vector3 x = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * 8f, z = new Vector3(x.z, 0f, -x.x), d;
            if (half) from += (x + z) * 0.5f;
            d = Flat(at - from);
            Vector3 to = from + x * Mathf.Round(Vector3.Dot(d, x) / 64f) + z * Mathf.Round(Vector3.Dot(d, z) / 64f);
            to.y = at.y;
            return to;
        }
    }
}
