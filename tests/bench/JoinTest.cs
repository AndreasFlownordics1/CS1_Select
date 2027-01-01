using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using ColossalFramework.Math;
using CS1Select;
using MoveIt;
using UnityEngine;
using Input = CS1Select.Input;
using Motion = CS1Select.Motion;
using Things = CS1Select.Things;

namespace Bench
{
    /// <summary>A bridge with low and high pillars, chosen by the height like the ones of the monorail.</summary>
    public class Stilts : RoadBridgeAI
    {
        public BuildingInfo Low, High;

        public override void GetNodeBuilding(ushort node, ref NetNode data, out BuildingInfo building, out float heightOffset)
        {
            heightOffset = 0f;
            building = (data.m_flags & NetNode.Flags.OnGround) != 0 ? null : data.m_elevation < 10 ? Low : High;
        }
    }

    /// <summary>
    /// Nodes that become one and two again, things that catch hold of each other, and pillars that follow the height. The city from before has to
    /// come back exactly, and nodes have to be joined as Move It joins them.
    /// </summary>
    public class JoinTest : CopyTest
    {
        private ushort[] _west, _east;
        private ushort[] _deck;
        private BuildingInfo _low, _high;

        private static NetNode[] Nodes { get { return NetManager.instance.m_nodes.m_buffer; } }
        private static NetSegment[] Roads { get { return NetManager.instance.m_segments.m_buffer; } }
        private static Vector3 At(ushort node) { return Nodes[node].m_position; }
        private static ushort Head(ushort road) { return Roads[road].m_startNode; }
        private static ushort Tail(ushort road) { return Roads[road].m_endNode; }

        protected override IEnumerator Play()
        {
            Build();
            More();
            _west = City.Road(_road, City.Land(-60f, -150f), City.Land(0f, -150f), City.Land(50f, -150f));
            _east = City.Road(_road, City.Land(75f, -150f), City.Land(150f, -150f));
            City.Finish();
            CityData data = new CityData();
            data.OnCreated(new SelectTest.CityFile());
            data.OnLoadData();
            yield return StartMod();
            Neighbour.Draws = System.Threading.Thread.CurrentThread.ManagedThreadId;
            Others.Add(typeof(Neighbour.Factory));
            City.Look(new Vector3(60f, City.Ground, -60f), 480f, 60f, 0f);
            Mod.Use(Mode.Move);
            Check(!Now.Snap && Now.Join, "it does not snap before it is asked to, and copies join");
            yield return Dragged();
            yield return Copied();
            yield return Station();
            yield return Lines();
            yield return Squares_();
            yield return Pillars_();
            yield return Random_();
            SelectTest.WakeMoveIt();
            yield return LikeMoveIt_();
            yield return Speed_();
            yield return StopMod();
        }

        private Dictionary<InstanceID, string> Tell()
        {
            Neighbour.Known.Clear(); Neighbour.Wrong.Clear();
            foreach (KeyValuePair<string, string> k in Portrait()) { string[] w = k.Key.Split(' '); if (w[0] == "node" || w[0] == "road") Neighbour.Known[w[0] == "node" ? Node(ushort.Parse(w[1])) : Road(ushort.Parse(w[1]))] = k.Key; }
            return new Dictionary<InstanceID, string>(Neighbour.Known);
        }

        private void Told(Dictionary<InstanceID, string> known, string what)
        {
            string lost = "";
            foreach (KeyValuePair<InstanceID, string> k in known) { string t; if (!Neighbour.Known.TryGetValue(k.Key, out t) || t != k.Value) lost += " " + k.Value; }
            Check(lost == "" && Neighbour.Wrong.Count == 0, what + ", and the other mod knows everything again:" + lost + " " + string.Join(", ", Neighbour.Wrong.ToArray()));
        }

        private IEnumerator Dragged()
        {
            ushort end = Tail(_west[1]), other = Head(_east[0]);
            City_ start = All_();
            yield return Take(Node(end));
            // Without Snap they stay two.
            yield return Drag(At(end), At(other) + new Vector3(-1.5f, 0f, 1f));
            yield return Press(false);
            yield return Done();
            Check(Things.There(Node(end)) && Things.There(Node(other)) && !(Colors.Steps.Last is JoinStep), "without Snap they stay two");
            Mod.Undo(); yield return Done();
            Same(start, "and it is taken back");
            Now.Snap = true; Mod.Refresh();
            Dictionary<InstanceID, string> known = Tell();
            yield return Drag(At(end), At(other) + new Vector3(-4f, 0f, 3f));
            yield return Frames(2);
            Check((At(end) - At(other)).magnitude < 0.01f, "the node catches hold of the other: " + (At(end) - At(other)));
            yield return Shoot("1 a node on another");
            yield return Press(false);
            yield return Done();
            City_ one = All_();
            Check(!Things.There(Node(end)) && Nodes[other].CountSegments() == 2 && Things.There(Road(_west[1])) && Tail(_west[1]) == other, "they are one, and the road is the same: " + Nodes[other].CountSegments());
            Check((Nodes[other].m_flags & NetNode.Flags.End) == 0, "the game sees that the road goes on: " + Nodes[other].m_flags);
            Check(Colors.Steps.Last is JoinStep && Colors.Steps.Last.What == "Move 1 thing, join 1 node", "one line in the list: " + Colors.Steps.Last.What);
            string lost = Netted();
            Check(lost == "", "the game can find every road: " + lost);
            foreach (InstanceID id in new List<InstanceID>(Neighbour.Known.Keys)) if (!Things.There(id)) Neighbour.Known.Remove(id);
            Neighbour.Known.Remove(Node(other)); Neighbour.Known.Remove(Road(_west[1]));
            yield return Shortcut(KeyCode.LeftControl, KeyCode.Z);
            yield return Done();
            Same(start, "Ctrl+Z makes them two and puts them back");
            Check(Only(Node(end)), "the node is selected again: " + Chosen);
            Told(known, "it is taken back");
            Mod.Redo(); yield return Done();
            Same(one, "and one again");
            Mod.Undo(); yield return Done();
            Same(start, "and two again");
            // The opposite while Alt is held.
            yield return Take(Node(end));
            yield return Point(At(end));
            yield return Press(true);
            yield return Point(Vector3.Lerp(At(end), At(other), 0.5f));
            Input.Keys = new KeyCode[] { KeyCode.LeftAlt };
            yield return Point(At(other) + new Vector3(-1.5f, 0f, 1f));
            float gap = (At(end) - At(other)).magnitude;
            yield return Press(false);
            Input.Keys = new KeyCode[0];
            yield return Done();
            Check(gap > 0.8f && Things.There(Node(end)), "with Alt it does not catch hold: " + gap);
            Mod.Undo(); yield return Done();
            Same(start, "taken back");
            // The two ends of one road, and two nodes that were close from before.
            Mod.Selection.Set(new InstanceID[] { Node(Head(_west[1])) });
            yield return Joined(Node(Head(_west[1])), At(end), true);
            Check(Things.There(Node(end)) && Things.There(Node(Head(_west[1]))), "the two ends of a road do not become one");
            Mod.Undo(); yield return Done();
            Same(start, "taken back once more");
            yield return Joined(Node(end), At(other) + new Vector3(-2f, 0f, 0f), false);
            yield return Joined(Node(end), At(other) + new Vector3(-1.5f, 0f, 1f), true);
            Check(Things.There(Node(end)) && Things.There(Node(other)), "two that were put close to each other stay two");
            Mod.Undo(); Mod.Undo(); yield return Done();
            Same(start, "taken back all the way");
            Now.Snap = false;
        }

        /// <summary>Every road and node is listed in the square of the map where the game looks for it.</summary>
        private static string Netted()
        {
            NetManager m = NetManager.instance;
            int[] nodes = new int[Nodes.Length], roads = new int[Roads.Length];
            for (int g = 0; g < m.m_nodeGrid.Length; g++)
            {
                for (ushort k = m.m_nodeGrid[g]; k != 0; k = Nodes[k].m_nextGridNode) { if (++nodes[k] > 1) return "node " + k + " twice"; if (g != Squares.At(At(k).z) * Squares.Count + Squares.At(At(k).x)) return "node " + k + " in the wrong square"; }
                for (ushort s = m.m_segmentGrid[g]; s != 0; s = Roads[s].m_nextGridSegment)
                {
                    Vector3 at = (At(Head(s)) + At(Tail(s))) * 0.5f;
                    if (++roads[s] > 1) return "road " + s + " twice";
                    if (g != Squares.At(at.z) * Squares.Count + Squares.At(at.x)) return "road " + s + " in the wrong square";
                }
            }
            for (int i = 1; i < nodes.Length; i++)
            {
                if (Nodes[i].m_flags == 0) continue;
                if (nodes[i] != 1) return "node " + i + " in no square";
                for (int j = 0; j < 8; j++) { ushort s = Nodes[i].GetSegment(j); if (s != 0 && Head(s) != i && Tail(s) != i) return "road " + s + " does not know node " + i; }
            }
            for (int i = 1; i < roads.Length; i++)
            {
                if (Roads[i].m_flags == 0) continue;
                if (roads[i] != 1) return "road " + i + " in no square";
                foreach (ushort k in new ushort[] { Head((ushort)i), Tail((ushort)i) }) { bool has = false; for (int j = 0; j < 8; j++) if (Nodes[k].GetSegment(j) == i) has = true; if (!has || Nodes[k].m_flags == 0) return "node " + k + " does not know road " + i; }
            }
            return "";
        }

        /// <summary>A move that puts a node somewhere, and joins it to what is there.</summary>
        private IEnumerator Joined(InstanceID node, Vector3 to, bool joins)
        {
            Mod.Selection.Set(new InstanceID[] { node });
            MoveStep s = new MoveStep(Mod.Selection.All);
            Vector3 by = to - Things.At(node);
            s.Want(new Motion(by.x, 0f, by.z, 0f), true);
            Mod.Moved(s, joins);
            yield return Done();
        }

        private IEnumerator Copied()
        {
            City_ start = All_();
            ushort end = Tail(_west[1]);
            // A piece of road in the hand, put on the end of another.
            Mod.Selection.Set(new InstanceID[] { Road(_east[0]) });
            Mod.Copy(); yield return Done();
            Vector3 half = (At(Tail(_east[0])) - At(Head(_east[0]))) * 0.5f;
            yield return Point(At(end) + new Vector3(0f, 0f, 0.8f) + half);
            yield return Shoot("2 a copy at the end of a road");
            yield return Press(true); yield return Press(false);
            yield return Done();
            City_ one = All_();
            Check(News(start, one).Count == 2 && Nodes[end].CountSegments() == 2, "the copy joins the road it is put on: " + string.Join(", ", new List<string>(News(start, one)).ToArray()) + ", " + Nodes[end].CountSegments());
            Check(Netted() == "", "the game can find every road: " + Netted());
            Mod.Undo(); yield return Done();
            Same(start, "the copy is taken away");
            Mod.Redo(); yield return Done();
            Same(one, "and is back with its join");
            Mod.Undo(); yield return Done();
            // Farther away it needs Snap, and gets the height of the other road.
            Now.Snap = true;
            Mod.Selection.Set(new InstanceID[] { Road(_east[0]) });
            Mod.Copy(); yield return Done();
            yield return Shortcut(KeyCode.LeftShift, KeyCode.PageUp);
            yield return Point(At(end) + new Vector3(4f, 0f, 3f) + half);
            yield return Press(true); yield return Press(false);
            yield return Done();
            City_ caught = All_();
            float far = 9f, up = 9f;
            foreach (string k in News(start, caught)) if (k.StartsWith("node")) { ushort n = ushort.Parse(k.Split(' ')[1]); far = (At(n) - At(end) - half * 2f).magnitude; up = At(n).y - At(end).y; }
            Check(News(start, caught).Count == 2 && far < 0.05f, "with Snap it is pulled there, also from a metre above: " + far + ", " + up);
            Mod.Undo(); yield return Done();
            Same(start, "the copy is taken away again");
            // The setting.
            Now.Snap = Now.Join = false;
            Mod.Selection.Set(new InstanceID[] { Road(_east[0]) });
            Blueprint b = Blueprint.ToCopy(Mod.Selection.All);
            Vector3 by = At(end) - At(Head(_east[0]));
            Mod.Place(b, new Placing { Middle = b.Middle, Motion = new Motion(by.x, 0f, by.z, 0f), Follow = true }); yield return Done();
            Check(News(start, All_()).Count == 3 && Nodes[end].CountSegments() == 1, "with Join off they stay two");
            Mod.Undo(); yield return Done();
            Now.Join = true;
            Same(start, "the setting changes nothing else");
        }

        /// <summary>The road of a station cannot leave it, so the other node does.</summary>
        private IEnumerator Station()
        {
            City_ start = All_();
            ushort inner = BuildingManager.instance.m_buildings.m_buffer[_stop.Building].m_netNode, west = inner;
            for (ushort k = inner; k != 0; k = Nodes[k].m_nextBuildingNode) if (At(k).x < At(west).x) west = k;
            ushort end = Head(_west[0]);
            Vector3 by = At(end) - At(west);
            Mod.Selection.Set(new InstanceID[] { _stop });
            MoveStep s = new MoveStep(Mod.Selection.All);
            s.Want(new Motion(by.x + 1f, 0f, by.z, 0f), true);
            Mod.Moved(s, true);
            yield return Done();
            Check(Things.There(Node(west)) && !Things.There(Node(end)) && Nodes[west].CountSegments() == 2, "a station takes the end of a road: " + Nodes[west].CountSegments());
            Mod.Undo(); yield return Done();
            Same(start, "and gives it back");
        }

        // Lines and squares

        private Snapper Hold(MoveStep s, ushort road) { return new Snapper(s.Spots(), s.Middle, s.Middle, false, road, s.Middle); }

        private IEnumerator Lines()
        {
            City_ start = All_();
            ushort mid = Head(_west[1]), a = Head(_west[0]), d = Tail(_west[1]);
            // Out of the line first, and then near it again.
            yield return Joined(Node(mid), At(mid) + new Vector3(0f, 0f, 25f), false);
            Now.Snap = true;
            yield return Take(Node(mid));
            yield return Drag(At(mid), City.Land(-20f, -146f));
            yield return Shoot("3 on the line between two");
            yield return Press(false);
            yield return Done();
            Vector3 at = At(mid);
            Check(Mathf.Abs(at.z + 150f) < 0.02f && Mathf.Abs(at.x + 20f) < 1.5f, "it lies on the line between its neighbours: " + at);
            foreach (ushort r in new ushort[] { _west[0], _west[1] })
            {
                Vector3 line = (At(Tail(r)) - At(Head(r))).normalized;
                Check(Vector3.Dot(Roads[r].m_startDirection, line) > 0.9999f && Vector3.Dot(Roads[r].m_endDirection, line) < -0.9999f, "and the roads are straight: " + Roads[r].m_startDirection + Roads[r].m_endDirection);
            }
            City_ straight = All_();
            Mod.Undo(); yield return Done();
            Mod.Redo(); yield return Done();
            Same(straight, "the line is there again after redo");
            Mod.Undo(); Mod.Undo(); yield return Done();
            Same(start, "and gone after undo");

            // A bend between two roads: the node has to lie on one round curve.
            ushort from = City.Node(_road, City.Land(300f, -100f)), one = City.Node(_road, City.Land(340f, -100f)), two = City.Node(_road, City.Land(370f, -85f)), three = City.Node(_road, City.Land(400f, -40f)), last = City.Node(_road, City.Land(400f, 0f));
            City.Segment(_road, from, one, Vector3.right, Vector3.left);
            ushort first = City.Segment(_road, one, two, At(two) - At(one), At(one) - At(two)), second = City.Segment(_road, two, three, At(three) - At(two), At(two) - At(three));
            City.Segment(_road, three, last, Vector3.forward, Vector3.back);
            City.Finish();
            City_ bend = All_();
            Mod.Selection.Set(new InstanceID[] { Node(two) });
            MoveStep s = new MoveStep(Mod.Selection.All);
            yield return Frames(2);
            Snapper hold = Hold(s, 0);
            Motion m = hold.To(new Motion(12f, 0f, 4f, 0f), true, true, true);
            Check(hold.Curve != null && hold.Guide.HasValue, "a curve through the ends catches the node");
            if (hold.Curve != null)
            {
                s.Want(m, true, hold.Curve);
                Mod.Moved(s);
                yield return Done();
                Vector3 inDir = first == 0 ? Vector3.zero : Roads[first].m_endDirection, outDir = Roads[second].m_startDirection;
                Check(Vector3.Dot(inDir, outDir) < -0.9999f && Vector3.Dot(Roads[first].m_startDirection, Vector3.right) > 0.9999f && Vector3.Dot(Roads[second].m_endDirection, Vector3.back) > 0.9999f, "all three corners are smooth: " + inDir + outDir + Roads[first].m_startDirection + Roads[second].m_endDirection);
                yield return Shoot("4 a smooth bend");
                Mod.Undo(); yield return Done();
                Same(bend, "the bend is taken back");
            }
            // A road by itself.
            Mod.Selection.Set(new InstanceID[] { Road(first) });
            s = new MoveStep(Mod.Selection.All);
            yield return Frames(2);
            Vector3 was = Things.At(Road(first));
            hold = Hold(s, first);
            m = hold.To(new Motion(2f, 0f, -5f, 0f), true, true, true);
            Check(hold.Caught && Mathf.Abs(was.z + m.Z + 100f) < 0.05f, "a road by itself goes on from the one before it: " + (was.z + m.Z));
            // Nothing around: it stays with the mouse.
            hold = Hold(s, first);
            m = hold.To(new Motion(200f, 0f, -300f, 0f), true, true, true);
            Check(!hold.Caught && m.X == 200f && m.Z == -300f, "far away nothing catches it");
            // The middle of a road.
            Mod.Selection.Set(new InstanceID[] { Node(from) });
            s = new MoveStep(Mod.Selection.All);
            yield return Frames(2);
            hold = Hold(s, 0);
            Vector3 to = City.Land(110f, -147f);
            m = hold.To(new Motion(to.x - At(from).x, 0f, to.z - At(from).z, 0f), true, true, true);
            Check(hold.Caught && hold.Joins.Count == 0 && Mathf.Abs(At(from).z + m.Z + 150f) < 0.02f, "the middle of a road catches it: " + (At(from).z + m.Z));
            foreach (ushort k in new ushort[] { from, one, two, three, last }) for (int i = 0; i < 8; i++) if (Nodes[k].GetSegment(i) != 0) NetManager.instance.ReleaseSegment(Nodes[k].GetSegment(i), false);
            Now.Snap = false;
            Colors.Steps.Clear();
            yield return Frames(4);
        }

        private IEnumerator Squares_()
        {
            // The house in front of the road with squares. The small city never works out which of them can be used.
            NetSegment q = Roads[_zoned.NetSegment];
            foreach (ushort b in new ushort[] { q.m_blockStartLeft, q.m_blockStartRight, q.m_blockEndLeft, q.m_blockEndRight }) ZoneManager.instance.m_blocks.m_buffer[b].m_valid = ulong.MaxValue;
            Mod.Selection.Set(new InstanceID[] { _plain });
            MoveStep s = new MoveStep(Mod.Selection.All);
            yield return Frames(2);
            Snapper hold = Hold(s, 0);
            Vector3 to = City.Land(-203f, -184f) - Things.At(_plain);
            Motion m = hold.To(new Motion(to.x, 0f, to.z, -Things.Angle(_plain)), true, true, true);
            Vector3 at = Things.At(_plain) + new Vector3(m.X, 0f, m.Z);
            Check(hold.Caught && Mathf.Abs(at.x + 203f) <= 4.01f && Mathf.Abs(at.z + 184f) <= 4.01f, "a house stands in the squares: " + at);
            ZoneBlock z = ZoneManager.instance.m_blocks.m_buffer[Roads[_zoned.NetSegment].m_blockStartRight];
            Vector3 corner = at + new Vector3(0f, 0f, 8f) - z.m_position;
            Check(Mathf.Abs(corner.x / 8f - Mathf.Round(corner.x / 8f)) < 0.01f && Mathf.Abs(corner.z / 8f - Mathf.Round(corner.z / 8f)) < 0.01f, "with its front between two of them: " + corner);
            Mod.Selection.Set(new InstanceID[] { _all[0] });
            s = new MoveStep(Mod.Selection.All);
            yield return Frames(2);
            m = Hold(s, 0).To(new Motion(to.x, 0f, to.z, 0f), true, true, true);
            Check(m.X == to.x && m.Z == to.z, "a prop does not");
        }

        // Pillars

        private static string Pillar(ushort node)
        {
            ushort b = Nodes[node].m_building;
            if (b == 0) return "none";
            Building p = BuildingManager.instance.m_buildings.m_buffer[b];
            Vector3 off = p.m_position - At(node);
            return p.Info.name + (p.m_flags == 0 ? " gone" : "") + (off.x * off.x + off.z * off.z > 0.001f ? " beside it " + off : "");
        }

        private static int Houses { get { int n = 0; foreach (Building b in BuildingManager.instance.m_buildings.m_buffer) if (b.m_flags != 0) n++; return n; } }

        private IEnumerator Pillars_()
        {
            List<BuildingInfo> small = Stage.Buildings.FindAll(delegate(BuildingInfo b) { return b != _house && b != _station && b.m_cellWidth <= 4 && b.m_cellLength <= 4 && (b.m_paths == null || b.m_paths.Length == 0); });
            _low = _house; _high = small.Count > 0 ? small[0] : _station;
            RoadBridgeAI old = (RoadBridgeAI)_bridge.m_netAI;
            Stilts ai = _bridge.gameObject.AddComponent<Stilts>();
            for (Type t = typeof(RoadBridgeAI); t != typeof(MonoBehaviour); t = t.BaseType) foreach (FieldInfo f in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)) f.SetValue(ai, f.GetValue(old));
            ai.Low = _low; ai.High = _high;
            _bridge.m_netAI = ai;
            // The bridges from before get theirs too.
            for (int k = 1; k < Nodes.Length; k++) if (Nodes[k].m_flags != 0 && (object)Nodes[k].Info == (object)_bridge) NetManager.instance.UpdateNode((ushort)k);
            Vector3 up = Vector3.up * 6f;
            _deck = City.Road(_bridge, City.Land(200f, -200f) + up, City.Land(260f, -200f) + up, City.Land(320f, -200f) + up);
            foreach (ushort r in _deck) foreach (ushort k in new ushort[] { Head(r), Tail(r) }) Nodes[k].m_elevation = 6;
            City.Finish();
            City_ start = All_();
            int houses = Houses;
            ushort mid = Tail(_deck[0]);
            Check(Pillar(mid) == _low.name, "the bridge in the test has pillars: " + Pillar(mid));
            yield return Step(new InstanceID[] { Node(mid) }, new Motion(5f, 8f, 3f, 0f), true);
            yield return Done();
            Check(Pillar(mid) == _high.name && Nodes[mid].m_elevation == 14 && Houses == houses, "lifted, it gets a high one: " + Pillar(mid) + ", " + Nodes[mid].m_elevation);
            City_ high = All_();
            Mod.Undo(); yield return Done();
            Same(start, "undo brings the low one back");
            Mod.Redo(); yield return Done();
            // The high one has another number the second time, and that is all.
            Check(Pillar(mid) == _high.name && Houses == houses, "redo gives the high one: " + Pillar(mid));
            yield return Step(new InstanceID[] { Node(mid) }, new Motion(0f, -20f, 0f, 0f), true);
            yield return Done();
            Check(Pillar(mid) == "none" && (Nodes[mid].m_flags & NetNode.Flags.OnGround) != 0, "on the ground it has none: " + Pillar(mid));
            Mod.Undo(); yield return Done();
            Check(Pillar(mid) == _high.name, "and it is back: " + Pillar(mid));
            Mod.Undo(); yield return Done();
            Same(start, "all of it is taken back");

            // Over a road there is no room for a pillar.
            Vector3 on = City.Land(110f, -150f) - At(mid);
            yield return Step(new InstanceID[] { Node(mid) }, new Motion(on.x, 0f, on.z, 0f), true);
            yield return Done();
            Check(Pillar(mid) == "none" && Houses == houses - 1, "it does not stand in the middle of a road: " + Pillar(mid));
            yield return Step(new InstanceID[] { Node(mid) }, new Motion(60f, 0f, -90f, 0f), true);
            yield return Done();
            Check(Pillar(mid) == _low.name && Houses == houses, "beside it, it gets one again: " + Pillar(mid));
            yield return Step(new InstanceID[] { Node(mid) }, new Motion(-6f, 0f, 11f, 0f), true);
            yield return Done();
            Check(Pillar(mid) == _low.name, "and that one follows: " + Pillar(mid));
            for (int i = 0; i < 3; i++) Mod.Undo();
            yield return Done();
            Same(start, "taken back past the road");

            // Together with its pillar in the selection, as a rectangle gives them.
            InstanceID pillar = House(Nodes[mid].m_building);
            InstanceID[] both = { pillar, Node(mid), Road(_deck[0]), Node(Head(_deck[0])) };
            yield return Step(both, new Motion(10f, 2f, -12f, 0.3f), true);
            yield return Done();
            Check(Pillar(mid) == _low.name && Houses == houses, "selected with its node it is moved once: " + Pillar(mid));
            Mod.Undo(); yield return Done();
            Same(start, "taken back");
            Mod.Selection.Set(both);
            Blueprint b2 = Blueprint.ToCopy(both);
            Mod.Place(b2, new Placing { Middle = b2.Middle, Motion = new Motion(0f, 8f, -70f, 0f), Follow = true }); yield return Done();
            int more = 0;
            foreach (string k in News(start, All_())) if (k.StartsWith("house")) more++;
            string kinds = "";
            foreach (string k in News(start, All_())) if (k.StartsWith("node")) kinds += " " + Pillar(ushort.Parse(k.Split(' ')[1]));
            Check(more == 2 && kinds == " " + _high.name + " " + _high.name, "a copy that is lifted gets one high pillar for each node: " + more + kinds);
            Mod.Undo(); yield return Done();
            Same(start, "the copy is taken away");
            Mod.Selection.Set(both); Mod.Delete(); yield return Done();
            Mod.Undo(); yield return Done();
            Same(start, "deleted and back with the same pillar");
            // A pillar alone.
            Mod.Selection.Set(new InstanceID[] { pillar }); Mod.Delete(); yield return Done();
            Check(Pillar(mid) == "none" && Houses == houses - 1, "a pillar can be deleted alone: " + Pillar(mid));
            Mod.Undo(); yield return Done();
            Same(start, "and comes back below its bridge");
        }

        /// <summary>Nodes that are put on each other over and over, and all the way back and forth.</summary>
        private IEnumerator Random_()
        {
            Colors.Steps.Clear();
            City_ start = All_();
            Dictionary<InstanceID, string> known = Tell();
            System.Random dice = new System.Random(5);
            List<City_> looks = new List<City_>();
            int joins = 0;
            string wrong = "";
            for (int i = 0; i < 30 && wrong == ""; i++)
            {
                List<ushort> all = new List<ushort>();
                for (int k = 1; k < Nodes.Length; k++) if (Nodes[k].m_flags != 0) all.Add((ushort)k);
                ushort a = all[dice.Next(all.Count)], b = all[dice.Next(all.Count)];
                InstanceID id = Node(a);
                ushort owner = NetNode.FindOwnerBuilding(a, 363f);
                if (owner != 0) id = House(Things.Whole(owner));
                Vector3 by = At(b) - At(a) + new Vector3((float)dice.NextDouble() * 2f - 1f, 0f, (float)dice.NextDouble() * 2f - 1f);
                by.y = At(b).y - At(a).y;
                // The game cuts a road in two where a new station crosses it, and that is not what this is about.
                if (owner == 0 && dice.Next(3) == 0)
                {
                    List<InstanceID> some = new List<InstanceID> { id };
                    for (int j = 0; j < 8; j++) if (Nodes[a].GetSegment(j) != 0) some.Add(Road(Nodes[a].GetSegment(j)));
                    Mod.Selection.Set(some);
                    Blueprint c = Blueprint.ToCopy(some);
                    if (c.Count == 0) { i--; continue; }
                    Mod.Place(c, new Placing { Middle = c.Middle, Motion = new Motion(by.x, by.y, by.z, 0f) });
                }
                else
                {
                    Mod.Selection.Set(new InstanceID[] { id });
                    MoveStep s = new MoveStep(Mod.Selection.All);
                    s.Want(new Motion(by.x, by.y, by.z, 0f), false);
                    Mod.Moved(s, true);
                }
                yield return Done();
                CityStep step = Colors.Steps.Last as CityStep;
                if (step is JoinStep) joins++;
                if (step != null && step.Failed > 0) wrong = "step " + i + " failed: " + step.Error;
                string lost = Netted() + Lost();
                if (lost != "") wrong = "step " + i + ": " + lost;
                looks.Add(All_());
            }
            Check(wrong == "" && joins > 8, "30 times a node is put on another, and " + joins + " of the moves join: " + wrong);
            for (int i = looks.Count - 1; i >= 0 && wrong == ""; i--)
            {
                string kind = Colors.Steps.Last.What;
                Mod.Undo(); yield return Done();
                string d = Differ(i == 0 ? start : looks[i - 1], All_()) + Netted();
                if (d != "") wrong = "step " + i + " (" + kind + "): " + d;
            }
            Check(wrong == "", "they are taken back one by one, exactly: " + wrong);
            if (wrong != "") yield break;
            Told(known, "after all of them");
            Mod.GoTo(Colors.Steps.List[0]);
            for (int i = 0; i < 6; i++) yield return Done();
            // Where two streets meet, the game draws a new name, and that is another one each time.
            string again = Differ(Unnamed(looks[looks.Count - 1]), Unnamed(All_())) + Netted() + Lost();
            Check(again == "", "all of them are done again: " + again);
            for (int i = 0; i < looks.Count; i++) Mod.Undo();
            for (int i = 0; i < 6; i++) yield return Done();
            Same(start, "and taken back at once");
        }

        private static City_ Unnamed(City_ c)
        {
            foreach (string k in new List<string>(c.Rest.Keys)) c.Rest[k] = System.Text.RegularExpressions.Regex.Replace(c.Rest[k], "seed [0-9]+", "");
            return c;
        }

        // With the real Move It

        private IEnumerator LikeMoveIt_()
        {
            ushort end = Tail(_west[1]);
            MoveItTool tool = MoveItTool.instance;
            typeof(MoveItTool).GetProperty("MergeNodes", Hidden).SetValue(tool, true, null);
            City_ start = All_();
            InstanceID[][] sets = { new InstanceID[] { Road(_east[0]) }, new InstanceID[] { _bent }, new InstanceID[] { Road(_west[0]), Road(_west[1]) } };
            for (int i = 0; i < sets.Length; i++)
                for (int j = 0; j < 3; j++)
                {
                    ushort first = Head(sets[i][0].NetSegment);
                    Vector3 to = j == 0 ? At(end) : j == 1 ? City.Land(-80f, 0f) : At(Head(_bent.NetSegment));
                    if (i == 1 && j == 2) continue;
                    Vector3 by = to - At(first) + new Vector3(1.2f, 0f, 0.9f);
                    Mod.Selection.Set(sets[i]);
                    Blueprint b = Blueprint.ToCopy(sets[i]);
                    Mod.Place(b, new Placing { Middle = b.Middle, Motion = new Motion(by.x, 0f, by.z, 0f), Follow = true });
                    yield return Done();
                    List<string> ours = Copies(start, true);
                    City_ now = All_();
                    Mod.Undo(); yield return Done();
                    string what = "copy " + i + " on node " + j;
                    Same(start, what + " is taken away");
                    HashSet<Instance> all = new HashSet<Instance>();
                    foreach (InstanceID id in sets[i]) all.Add(id);
                    MoveIt.Action.selection = all;
                    DuplicateAction d = new DuplicateAction { moveDelta = new Vector3(by.x, 0f, by.z), followTerrain = true };
                    d.center = b.Middle;
                    typeof(MoveItTool).GetMethod("GetMergingNodes", Hidden).Invoke(tool, new object[] { d, d.moveDelta, 0f, d.center });
                    ActionQueue.instance.Push(d);
                    ActionQueue.instance.Do();
                    yield return Frames(4);
                    List<string> theirs = Copies(start, false);
                    string same = Unlike(ours, theirs);
                    Check(same == "" && ours.Count > 0, what + " joins like Move It's: " + same);
                    ushort target = j == 0 ? end : j == 1 ? City.NodeAt(_road, City.Land(-80f, 0f)) : Head(_bent.NetSegment);
                    string has;
                    now.Rest.TryGetValue("node " + target, out has);
                    Check(has != null && System.Text.RegularExpressions.Regex.Match(has, "roads ([0-9,]*)").Groups[1].Value.Split(',').Length == Nodes[target].CountSegments(), what + " gives the node as many roads: " + has);
                    ActionQueue.instance.Undo();
                    yield return Frames(4);
                    string left = Differ(start, All_());
                    if (left != "") { Note("Move It itself does not take away " + what + ": " + left); start = All_(); if (!Things.There(Node(end)) || !Things.There(Road(_west[1]))) yield break; }
                }
        }

        private IEnumerator Speed_()
        {
            yield return PointAway();
            List<InstanceID> all = new List<InstanceID>();
            for (int i = 0; i < 60; i++)
            {
                Vector3[] row = new Vector3[20];
                for (int j = 0; j < row.Length; j++) row[j] = City.Land(-900f + j * 60f, -400f - i * 20f);
                foreach (ushort r in City.Road(_road, row)) { all.Add(Road(r)); if (!all.Contains(Node(Head(r)))) all.Add(Node(Head(r))); all.Add(Node(Tail(r))); }
            }
            City.Finish();
            MoveStep s = new MoveStep(all.ToArray());
            yield return Frames(2);
            System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
            Snapper hold = Hold(s, 0);
            double begin = clock.Elapsed.TotalMilliseconds;
            clock.Reset(); clock.Start();
            for (int i = 0; i < 20; i++) hold.To(new Motion(300f + i, 0f, 200f + i, 0.1f), true, true, true);
            Note("1,200 nodes: getting ready to catch takes " + begin.ToString("0.0") + " ms, and each picture " + (clock.Elapsed.TotalMilliseconds / 20).ToString("0.00") + " ms.");
            Check(clock.Elapsed.TotalMilliseconds / 20 < 6, "it is quick enough for every picture");
        }
    }
}
