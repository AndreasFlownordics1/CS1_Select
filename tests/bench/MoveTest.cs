using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using ColossalFramework.Math;
using ColossalFramework.UI;
using CS1Select;
using MoveIt;
using UnityEngine;
using Input = CS1Select.Input;
using Motion = CS1Select.Motion;
using Things = CS1Select.Things;

namespace Bench
{
    /// <summary>
    /// Selects and moves with the mouse and the keys, and gives the same moves to the real Move It. Afterwards everything has to stand in the
    /// same place. Taking it back has to give exactly the city from before.
    /// </summary>
    public class MoveTest : BenchTest
    {
        protected PropInfo _bench;
        protected TreeInfo _oak;
        protected BuildingInfo _house;
        protected NetInfo _road, _bridge;
        protected readonly List<InstanceID> _all = new List<InstanceID>();
        protected InstanceID _whole, _part, _inner, _plain, _bent, _straight, _zoned;

        protected static InstanceID Prop(ushort i) { return new InstanceID { Prop = i }; }
        protected static InstanceID House(ushort i) { return new InstanceID { Building = i }; }
        protected static InstanceID Node(ushort i) { return new InstanceID { NetNode = i }; }
        protected static InstanceID Road(ushort i) { return new InstanceID { NetSegment = i }; }
        protected static InstanceID Tree(uint i) { return new InstanceID { Tree = i }; }

        protected override IEnumerator Play()
        {
            Build();
            yield return StartMod();
            // The window lies to the right of the middle.
            City.Look(new Vector3(110f, City.Ground, 0f), 520f, 50f, 0f);
            yield return Clicking();
            yield return Drawing();
            yield return Dragging();
            yield return Grabbing();
            yield return Turning();
            yield return Pressing();
            yield return Lists();
            yield return Zones();
            SelectTest.WakeMoveIt();
            yield return LikeMoveIt();
            yield return Many();
            yield return Gone();
            yield return Speed();
            yield return StopMod();
            Check(City.Tools.GetComponent<MoveTool>() == null, "nothing is left when the city closes");
        }

        protected void Build()
        {
            _bench = SelectTest.Make("123.Bench_Data");
            _oak = Oak();
            _house = Stage.Buildings.Find(delegate(BuildingInfo b) { return b.name == "L1 2x2 Detached01"; });
            _road = Stage.Nets.Find(delegate(NetInfo n) { return n.name == "Basic Road"; });
            _bridge = Stage.Nets.Find(delegate(NetInfo n) { return n.name == "Basic Road Elevated"; });
            ushort[] main = City.Road(_road, City.Land(-240f, 0f), City.Land(-160f, 0f), City.Land(-80f, 0f), City.Land(0f, 0f), City.Land(80f, 0f));
            City.Road(_road, City.Land(-80f, 0f), City.Land(-80f, -80f));
            City.Road(_bridge, City.Land(-240f, 90f), City.Land(-160f, 90f), City.Land(-80f, 90f));
            _straight = Road(main[1]);
            // A bend: out to the east at one end, and to the north at the other.
            ushort from = City.Node(_road, City.Land(100f, 60f)), to = City.Node(_road, City.Land(160f, 120f));
            _bent = Road(City.Segment(_road, from, to, Vector3.right, Vector3.back));
            _plain = House(City.House(_house, City.Land(-30f, 50f), 30f));
            // A building with a part, and a node of its own, as a station has them.
            _whole = House(City.House(_house, City.Land(30f, 60f), 0f));
            _part = House(City.House(_house, City.Land(55f, 60f), 90f));
            Building[] houses = BuildingManager.instance.m_buildings.m_buffer;
            houses[_whole.Building].m_subBuilding = _part.Building;
            houses[_part.Building].m_parentBuilding = _whole.Building;
            ushort inner = City.Node(_road, City.Land(30f, 85f)), end = City.Node(_road, City.Land(60f, 85f));
            City.Segment(_road, inner, end, Vector3.right, Vector3.left);
            NetNode[] nodes = NetManager.instance.m_nodes.m_buffer;
            houses[_whole.Building].m_netNode = inner;
            nodes[inner].m_nextBuildingNode = end;
            nodes[inner].m_flags |= NetNode.Flags.Untouchable; nodes[end].m_flags |= NetNode.Flags.Untouchable;
            _inner = Node(inner);
            for (int i = 0; i < 6; i++) _all.Add(Prop(SelectTest.Prop(_bench, City.Land(-60f + 24f * i, -50f))));
            for (int i = 0; i < 4; i++)
            {
                uint tree;
                if (!TreeManager.instance.CreateTree(out tree, ref SimulationManager.instance.m_randomizer, _oak, City.Land(100f + 20f * i, -60f), true)) throw new Exception("No tree was made.");
                _all.Add(Tree(tree));
            }
            _all.Add(_plain); _all.Add(_whole);
            for (int i = 1; i < nodes.Length; i++) if (nodes[i].m_flags != 0 && i != inner && i != end) _all.Add(Node((ushort)i));
            NetSegment[] roads = NetManager.instance.m_segments.m_buffer;
            for (int i = 1; i < roads.Length; i++) if (roads[i].m_flags != 0 && roads[i].m_startNode != inner) _all.Add(Road((ushort)i));
            NetTool.m_zoneGridFlags = NetSegment.Flags2.ZoneBoth;
            _zoned = Road(City.Road(_road, City.Land(-240f, -160f), City.Land(-160f, -160f))[0]);
            NetTool.m_zoneGridFlags = NetSegment.Flags2.ZoneNone;
            City.Finish();
            // One is on its own height, and has to stay so.
            PropManager.instance.m_props.m_buffer[_all[1].Prop].FixedHeight = true;
        }

        private static TreeInfo Oak()
        {
            GameObject o = new GameObject("789.Oak_Data");
            o.SetActive(false);
            TreeInfo t = o.AddComponent<TreeInfo>();
            t.m_generatedInfo = ScriptableObject.CreateInstance<TreeInfoGen>();
            t.m_generatedInfo.m_size = new Vector3(9f, 14f, 9f);
            t.m_class = ScriptableObject.CreateInstance<ItemClass>();
            t.m_class.m_layer = ItemClass.Layer.Default;
            t.m_variations = new TreeInfo.Variation[0];
            t.m_prefabInitialized = true;
            PrefabCollection<TreeInfo>.PrefabData d = new PrefabCollection<TreeInfo>.PrefabData { m_name = o.name, m_refcount = 1, m_prefab = t };
            foreach (string list in new string[] { "m_scenePrefabs", "m_simulationPrefabs" })
            {
                FastList<PrefabCollection<TreeInfo>.PrefabData> all = (FastList<PrefabCollection<TreeInfo>.PrefabData>)typeof(PrefabCollection<TreeInfo>).GetField(list, Hidden).GetValue(null);
                t.m_prefabDataIndex = all.m_size;
                all.Add(d);
            }
            ((Dictionary<string, PrefabCollection<TreeInfo>.PrefabData>)typeof(PrefabCollection<TreeInfo>).GetField("m_prefabDict", Hidden).GetValue(null))[o.name] = d;
            return t;
        }

        // What the city looks like

        /// <summary>None while another mod has them.</summary>
        protected static PropInstance[] Props { get { return Things.HasProps ? PropManager.instance.m_props.m_buffer : new PropInstance[0]; } }

        /// <summary>Everything a move can change, for everything in the city.</summary>
        protected Dictionary<string, float[]> Look()
        {
            Dictionary<string, float[]> all = new Dictionary<string, float[]>();
            Building[] b = BuildingManager.instance.m_buildings.m_buffer;
            for (int i = 1; i < b.Length; i++) if (b[i].m_flags != 0) all["house " + i] = new float[] { b[i].m_position.x, b[i].m_position.y, b[i].m_position.z, Mathf.Cos(b[i].m_angle), Mathf.Sin(b[i].m_angle), (b[i].m_flags & Building.Flags.FixedHeight) != 0 ? 1 : 0 };
            NetNode[] n = NetManager.instance.m_nodes.m_buffer;
            for (int i = 1; i < n.Length; i++) if (n[i].m_flags != 0) all["node " + i] = new float[] { n[i].m_position.x, n[i].m_position.y, n[i].m_position.z };
            NetSegment[] s = NetManager.instance.m_segments.m_buffer;
            for (int i = 1; i < s.Length; i++) if (s[i].m_flags != 0) all["road " + i] = new float[] { s[i].m_startDirection.x, s[i].m_startDirection.y, s[i].m_startDirection.z, s[i].m_endDirection.x, s[i].m_endDirection.y, s[i].m_endDirection.z };
            PropInstance[] p = Props;
            for (int i = 1; i < p.Length; i++) if (p[i].m_flags != 0) all["prop " + i] = new float[] { p[i].Position.x, p[i].Position.y, p[i].Position.z, Mathf.Cos(p[i].Angle), Mathf.Sin(p[i].Angle), p[i].FixedHeight ? 1 : 0 };
            TreeInstance[] t = TreeManager.instance.m_trees.m_buffer;
            for (int i = 1; i < t.Length; i++) if (t[i].m_flags != 0) all["tree " + i] = new float[] { t[i].Position.x, t[i].Position.y, t[i].Position.z, t[i].FixedHeight ? 1 : 0 };
            return all;
        }

        /// <summary>What is not the same, or nothing.</summary>
        protected static string Differ(Dictionary<string, float[]> a, Dictionary<string, float[]> b, float by, bool flags)
        {
            string all = "";
            int n = 0;
            if (a.Count != b.Count) return a.Count + " things and " + b.Count;
            foreach (KeyValuePair<string, float[]> k in a)
            {
                float[] other;
                if (!b.TryGetValue(k.Key, out other)) return k.Key + " is gone";
                bool flagged = k.Key.StartsWith("house") || k.Key.StartsWith("prop") || k.Key.StartsWith("tree");
                for (int i = 0; i < k.Value.Length - (flagged && !flags ? 1 : 0); i++)
                {
                    if (Mathf.Abs(k.Value[i] - other[i]) <= by) continue;
                    if (n++ < 4) all += "; " + k.Key + " value " + i + ": " + k.Value[i] + " and " + other[i];
                    break;
                }
            }
            return n == 0 ? "" : n + " differ" + all;
        }

        /// <summary>The game finds buildings by the square they stand in. Every one has to be there once, and nowhere else.</summary>
        protected static string Lost()
        {
            Building[] b = BuildingManager.instance.m_buildings.m_buffer;
            int[] times = new int[b.Length];
            ushort[] grid = BuildingManager.instance.m_buildingGrid;
            for (int g = 0; g < grid.Length; g++)
                for (ushort i = grid[g]; i != 0; i = b[i].m_nextGridBuilding)
                {
                    if (++times[i] > 1) return "house " + i + " is listed twice";
                    if (g != Squares.At(b[i].m_position.z) * Squares.Count + Squares.At(b[i].m_position.x)) return "house " + i + " is in the wrong square";
                }
            for (int i = 1; i < b.Length; i++) if (b[i].m_flags != 0 && times[i] != 1) return "house " + i + " is in no square";
            ushort[] far = BuildingManager.instance.m_buildingGrid2;
            int side = (int)Mathf.Sqrt(far.Length);
            for (int g = 0; g < far.Length; g++)
            {
                int n = 0;
                for (ushort i = far[g]; i != 0; i = b[i].m_nextGridBuilding2)
                {
                    if (++n > b.Length) return "the list for far away goes round";
                    int x = Mathf.Clamp((int)((b[i].m_position.x / 64f + 135f) * side / 270f), 0, side - 1), z = Mathf.Clamp((int)((b[i].m_position.z / 64f + 135f) * side / 270f), 0, side - 1);
                    if (g != z * side + x) return "house " + i + " is in the wrong square for far away";
                }
            }
            return "";
        }

        // With the mouse

        protected Vector3 Over(InstanceID id) { return (id.Type == InstanceType.NetSegment ? NetManager.instance.m_segments.m_buffer[id.NetSegment].m_middlePosition : Things.Middle(id)) + Vector3.up * (id.Type == InstanceType.Prop || id.Type == InstanceType.Building ? 3f : id.Type == InstanceType.Tree ? 5f : 0f); }
        protected bool Only(params InstanceID[] ids) { return new HashSet<InstanceID>(Mod.Selection.All).SetEquals(ids); }
        protected string Chosen { get { return string.Join(", ", Array.ConvertAll(Mod.Selection.All, delegate(InstanceID i) { return i.Type + " " + i.Index; })); } }

        protected IEnumerator Take(InstanceID id, params KeyCode[] keys)
        {
            yield return Point(Over(id));
            Input.Keys = keys;
            yield return Press(true);
            yield return Press(false);
            Input.Keys = new KeyCode[0];
            yield return null;
        }

        /// <summary>The land around it is brought in order after a moment.</summary>
        protected IEnumerator Slow() { yield return Wait(0.45f); yield return Frames(3); }
        /// <summary>The same without the moment.</summary>
        protected IEnumerator Rest() { yield return Frames(2); MoveStep.Tick(true); yield return Frames(2); }

        private IEnumerator Clicking()
        {
            yield return Shortcut(KeyCode.M);
            Check(Mod.Mode == Mode.Move && City.Tools.CurrentTool is MoveTool, "M takes the tool");
            string wrong = "";
            foreach (InstanceID id in new InstanceID[] { _all[0], _all[7], _plain, _whole, _straight, _bent, Node(City.NodeAt(_road, City.Land(-160f, 0f))) })
            {
                yield return Take(id);
                if (!Only(id)) wrong += " | " + id.Type + " " + id.Index + " gave " + Chosen;
            }
            Check(wrong == "", "a click selects each kind of thing" + wrong);
            yield return Take(_part);
            Check(Only(_whole), "a part of a building selects the whole: " + Chosen);
            yield return Take(_all[2], KeyCode.LeftShift);
            Check(Only(_whole, _all[2]), "shift adds one: " + Chosen);
            yield return Take(_all[2], KeyCode.LeftShift);
            Check(Only(_whole), "and takes it away again: " + Chosen);
            yield return Point(City.Land(-200f, -80f));
            yield return Press(true); yield return Press(false);
            Check(Only(_whole), "a click on empty land changes nothing");
            yield return Shoot("1 one selected");
        }

        protected IEnumerator Drag(Vector3 from, Vector3 to)
        {
            yield return Point(from);
            yield return Press(true);
            yield return Point(Vector3.Lerp(from, to, 0.5f));
            yield return Point(to);
        }

        private IEnumerator Drawing()
        {
            Filter filter = Mod.Settings.Filter;
            yield return Drag(City.Land(-70f, -30f), City.Land(70f, -70f));
            yield return Shoot("2 rectangle");
            yield return Press(false);
            yield return Frames(3);
            Check(Only(_all.GetRange(0, 6).ToArray()), "a rectangle selects the props in it: " + Chosen);
            filter.Only(Kind.Trees);
            yield return Drag(City.Land(-70f, -30f), City.Land(170f, -75f));
            yield return Press(false);
            yield return Frames(3);
            Check(Only(_all.GetRange(6, 4).ToArray()), "with only trees chosen it leaves the props: " + Chosen);
            filter.Only(Kind.Trees);
            Input.Keys = new KeyCode[] { KeyCode.LeftAlt };
            yield return Drag(City.Land(90f, -45f), City.Land(130f, -75f));
            yield return Press(false);
            Input.Keys = new KeyCode[0];
            yield return Frames(3);
            Check(Only(_all[8], _all[9]), "with Alt it takes away: " + Chosen);
            Mod.Undo();
            Check(Only(_all.GetRange(6, 4).ToArray()), "a selection can be taken back: " + Chosen);
            Mod.Redo();
            Check(Only(_all[8], _all[9]), "and done again: " + Chosen);
        }

        private IEnumerator Dragging()
        {
            foreach (InstanceID id in new InstanceID[] { _all[0], _whole, _all[1] })
            {
                Dictionary<string, float[]> before = Look();
                Vector3 at = Things.At(id), part = Things.At(_part) - Things.At(_whole), inner = Things.At(_inner) - Things.At(_whole);
                yield return Take(id);
                yield return Drag(Over(id), Over(id) + new Vector3(37f, 0f, -21f));
                if (id == _whole) yield return Shoot("3 dragging");
                yield return Press(false);
                yield return Slow();
                Vector3 now = Things.At(id);
                Check(Mathf.Abs(now.x - at.x - 37f) < 1.5f && Mathf.Abs(now.z - at.z + 21f) < 1.5f && Mathf.Abs(now.y - at.y) < 0.05f, id.Type + " follows the mouse: " + (now - at));
                Check((Things.At(_part) - Things.At(_whole) - part).magnitude < 0.01f && (Things.At(_inner) - Things.At(_whole) - inner).magnitude < 0.01f, "the parts of a building come along");
                Check(Lost() == "", "the game can find every building: " + Lost());
                Dictionary<string, float[]> moved = Look();
                yield return Shortcut(KeyCode.LeftControl, KeyCode.Z);
                yield return Slow();
                Check(Differ(before, Look(), 0f, true) == "", "Ctrl+Z puts it back exactly: " + Differ(before, Look(), 0f, true));
                yield return Shortcut(KeyCode.LeftControl, KeyCode.Y);
                yield return Slow();
                Check(Differ(moved, Look(), 0f, true) == "", "Ctrl+Y does it again: " + Differ(moved, Look(), 0f, true));
                Check(Lost() == "", "the game can still find every building: " + Lost());
                yield return Shortcut(KeyCode.LeftControl, KeyCode.Z);
                yield return Slow();
            }
        }

        /// <summary>Presses on something that is not selected, and pulls. That has to be enough.</summary>
        private IEnumerator Grabbing()
        {
            Dictionary<string, float[]> before = Look();
            Vector3 by = new Vector3(20f, 0f, 14f);
            InstanceID end = Node(City.NodeAt(_road, City.Land(-240f, 0f))), first = Road(NetManager.instance.m_nodes.m_buffer[end.NetNode].GetSegment(0));

            foreach (InstanceID id in new InstanceID[] { _all[0], _plain, end })
            {
                Mod.Select(new InstanceID[] { _all[7] });
                Vector3 at = Things.At(id);
                yield return Drag(Over(id), Over(id) + by);
                yield return Press(false);
                yield return Slow();
                Vector3 now = Things.At(id) - at;
                Check(Only(id) && Mathf.Abs(now.x - by.x) < 1.5f && Mathf.Abs(now.z - by.z) < 1.5f, id.Type + " is picked up and moved in one go: " + Chosen + ", " + now);
                if (id == end) { Check(Crooked(first) < 0.001f, "a straight road stays straight when its end is pulled: " + Crooked(first)); yield return Shoot("3b pulled"); }
                yield return Undone(before, "picking up " + id.Type);
            }

            // A road by itself bends, and can be taken hold of again.
            Mod.Select(new InstanceID[0]);
            yield return Drag(Over(_straight), Over(_straight) + new Vector3(0f, 0f, 16f));
            yield return Press(false);
            yield return Slow();
            Check(Only(_straight) && Crooked(_straight) > 0.05f, "a road is picked up and bent in one go: " + Chosen + ", " + Crooked(_straight));
            float once = Crooked(_straight);
            yield return Drag(Over(_straight), Over(_straight) + new Vector3(0f, 0f, 16f));
            yield return Press(false);
            yield return Slow();
            Check(Only(_straight) && Crooked(_straight) > once + 0.05f, "and once more: " + Chosen + ", " + Crooked(_straight));
            yield return Undone(before, "bending");

            // The road comes along with the mouse, wherever it is held, and also when it is bent already.
            foreach (InstanceID road in new InstanceID[] { _straight, _bent }) foreach (float along in new float[] { 0.35f, 0.5f, 0.6f }) foreach (float far in new float[] { 6f, 15f, -12f })
            {
                Mod.Select(new InstanceID[0]);
                Bezier3 line = Line(road);
                Vector3 hold = line.Position(along), side = line.Tangent(along).normalized, hand = hold + new Vector3(-side.z, 0f, side.x) * far;
                yield return Drag(hold, hand);
                yield return Wait(0.2f);
                yield return Press(false);
                yield return Slow();
                Vector3 miss = Line(road).Position(along) - hand;
                miss.y = 0f;
                Check(Only(road) && miss.magnitude < 1.5f + Mathf.Abs(far) * (road == _bent ? 0.3f : 0f), "a road held at " + along + " and pulled " + far + " m lies under the mouse: " + miss.magnitude + " m off, " + Chosen); Note(road.Index + " at " + along + " far " + far + ": " + miss.magnitude);
                yield return Undone(before, "the pull");
            }
            Smooth();

            // Almost straight: the lines from its ends meet right at one of them, and that end was turned all the way around.
            foreach (float skew in new float[] { 0.3f, 1f, 3f }) foreach (bool atStart in new bool[] { false, true })
            {
                NetSegment[] roads = NetManager.instance.m_segments.m_buffer;
                Vector3 keepStart = roads[_straight.NetSegment].m_startDirection, keepEnd = roads[_straight.NetSegment].m_endDirection;
                if (atStart) roads[_straight.NetSegment].m_startDirection = Quaternion.Euler(0f, skew, 0f) * keepStart; else roads[_straight.NetSegment].m_endDirection = Quaternion.Euler(0f, skew, 0f) * keepEnd;
                Mod.Select(new InstanceID[0]);
                Vector3 mid = Line(_straight).Position(0.5f);
                yield return Drag(mid, mid + new Vector3(0f, 0f, 3f));
                yield return Wait(0.2f);
                yield return Press(false);
                yield return Slow();
                Vector3 went = Line(_straight).Position(0.5f) - mid;
                Check(Only(_straight) && Crooked(_straight) < 0.35f && Mathf.Abs(went.z - 3f) < 0.6f, "a road that is " + skew + " degrees from straight bends evenly: " + Crooked(_straight) + ", went " + went);
                Mod.Undo();
                yield return Rest();
                roads[_straight.NetSegment].m_startDirection = keepStart; roads[_straight.NetSegment].m_endDirection = keepEnd;
            }

            // TM:PE counts up the number a road was built with, whenever it has looked at the road. It is still the same road.
            foreach (InstanceID id in new InstanceID[] { _straight, end })
            {
                Mod.Select(new InstanceID[0]);
                InstanceID its = id == end ? first : id;
                Vector3 hold = id == end ? Over(end) : Line(id).Position(0.5f), hand = hold;
                yield return Drag(hold, hold + new Vector3(0f, 0f, 4f));
                for (int i = 0; i < 6; i++)
                {
                    // As TM:PE does it, for every road around, and the hand rests long enough for the land to be worked out.
                    Counted();
                    yield return Wait(0.35f);
                    hand = hold + new Vector3(i % 2 * 3f, 0f, i % 2 == 0 ? -9f : 12f);
                    yield return Point(hand);
                    yield return Wait(0.1f);
                }
                Vector3 now = id == end ? Things.At(end) : Line(id).Position(0.5f);
                Check(Mathf.Abs(now.z - hand.z) < 1.5f, "it stays in the hand when TM:PE has looked at the road, " + id.Type + ": " + (now - hand));
                if (id == end) Check(Crooked(its) < 0.001f, "and its road stays straight when the node goes back and forth: " + Crooked(its));
                yield return Press(false);
                yield return Slow();
                Counted();
                yield return Undone(before, "a pull that TM:PE has seen, " + id.Type);
            }

            // Let go in the same picture as the pull is seen in.
            Mod.Select(new InstanceID[0]);
            yield return Point(Line(_straight).Position(0.5f));
            yield return Press(true);
            yield return Wait(0.2f);
            Input.mousePosition = City.OnScreen(Line(_straight).Position(0.5f) + new Vector3(0f, 0f, 10f));
            Input.Down = false;
            yield return Slow();
            Check(Only(_straight) && Crooked(_straight) > 0.1f, "a pull in one picture is not lost: " + Chosen + ", " + Crooked(_straight));
            yield return Undone(before, "one picture");

            // The mouse has left the road when the press is seen.
            Mod.Select(new InstanceID[0]);
            yield return Point(Line(_straight).Position(0.5f));
            Vector3 left = Line(_straight).Position(0.5f) + new Vector3(0f, 0f, 14f);
            Input.mousePosition = City.OnScreen(left);
            Input.Down = true;
            yield return Wait(0.2f);
            yield return Point(left + new Vector3(0f, 0f, 10f));
            yield return Press(false);
            yield return Slow();
            Check(Only(_straight) && Crooked(_straight) > 0.1f, "a quick hand still gets the road: " + Chosen + ", " + Crooked(_straight));
            yield return Undone(before, "a quick hand");

            // Pressed while something is on its way out, and pulled before it is over.
            Mod.Select(new InstanceID[] { _all[7] });
            yield return Point(Line(_straight).Position(0.5f));
            Mod.Delete();
            Input.Down = true;
            yield return null;
            Check(Mod.Busy, "it is busy at the press");
            yield return Point(left);
            yield return Wait(0.3f);
            yield return Press(false);
            yield return Slow();
            Check(Only(_straight) && Crooked(_straight) > 0.1f, "a press while it is busy still gets the road: " + Chosen + ", " + Crooked(_straight));
            yield return Undone(before, "a press while it is busy");

            // Alt on a road is the node in its nearest end, and then the other.
            NetSegment both = NetManager.instance.m_segments.m_buffer[_straight.NetSegment];
            InstanceID one = Node(both.m_startNode), two = Node(both.m_endNode);
            Vector3 near = Vector3.Lerp(Things.At(one), Things.At(two), 0.35f);
            Mod.Select(new InstanceID[] { _straight });
            yield return Point(near);
            for (int i = 0; i < 4; i++)
            {
                Input.Keys = i < 2 ? new KeyCode[] { KeyCode.LeftAlt } : new KeyCode[] { KeyCode.LeftAlt, KeyCode.LeftShift };
                if (i == 0) yield return Shoot("3c the node of a road");
                yield return Press(true);
                yield return Press(false);
                Input.Keys = new KeyCode[0];
                Check(i == 0 ? Only(one) : i == 1 ? Only(two) : i == 2 ? Only(one, two) : Only(one), "Alt on a road, click " + (i + 1) + ": " + Chosen);
            }
            Mod.Select(new InstanceID[] { _straight, _plain });
            Input.Keys = new KeyCode[] { KeyCode.LeftAlt };
            yield return Press(true);
            yield return Press(false);
            Input.Keys = new KeyCode[0];
            Check(Only(_plain), "in a larger selection Alt takes the road away: " + Chosen);

            // The road is selected too, but only one of its ends.
            Mod.Select(new InstanceID[] { end, first });
            yield return Drag(Over(end), Over(end) + by);
            yield return Press(false);
            yield return Slow();
            Check(Crooked(first) < 0.001f, "a straight road stays straight when it is selected with one end: " + Crooked(first));
            yield return Undone(before, "one end and the road");

            // Snap is off, and the key turns it on for this one.
            ushort other = City.NodeAt(_bridge, City.Land(-240f, 90f));
            Vector3 there = NetManager.instance.m_nodes.m_buffer[other].m_position;
            Check(!Mod.Settings.Snap, "Snap is off from the start");
            Mod.Settings.Join = false;
            foreach (KeyCode key in new KeyCode[] { KeyCode.LeftControl, KeyCode.LeftAlt })
            {
                // Ctrl has to pick it up too. Alt on something that is not selected takes away.
                Mod.Select(key == KeyCode.LeftAlt ? new InstanceID[] { end } : new InstanceID[0]);
                yield return Point(Over(end));
                Input.Keys = new KeyCode[] { key };
                yield return Drag(Over(end), City.Land(-237.5f, 88f));
                yield return Press(false);
                Input.Keys = new KeyCode[0];
                yield return Slow();
                Vector3 off = Things.At(end) - there;
                off.y = 0f;
                Check(Only(end) && off.magnitude < 0.05f, key + " held from before the click snaps: " + Chosen + ", " + off);
                yield return Undone(before, key.ToString());
            }

            Mod.Settings.Join = true;

            // With shift it is a rectangle, also from the top of something.
            Mod.Select(new InstanceID[0]);
            Input.Keys = new KeyCode[] { KeyCode.LeftShift };
            yield return Drag(Over(_all[0]) + new Vector3(0f, 0f, 1f), City.Land(-20f, -58f));
            yield return Press(false);
            Input.Keys = new KeyCode[0];
            yield return Frames(3);
            Check(Mod.Selection.Has(_all[1]) && Differ(before, Look(), 0f, true) == "", "with shift it is a rectangle: " + Chosen);

            // The mouse jumps, and the button goes down in the same picture.
            Mod.Select(new InstanceID[0]);
            yield return Point(Over(_plain));
            Input.mousePosition = City.OnScreen(Over(_all[7]));
            Input.Down = true;
            yield return null;
            Input.Down = false;
            yield return Frames(2);
            Check(Only(_all[7]), "a quick click takes what is under the mouse now: " + Chosen);

            // Pressed while something else is on its way in.
            Mod.Select(new InstanceID[0]);
            Vector3 was = Things.At(_all[0]);
            yield return Point(Over(_all[0]));
            for (int i = 0; i < 6; i++) Work.Simulation(delegate { });
            Input.Down = true;
            yield return null;
            Check(Mod.Busy, "the test keeps the mod busy");
            while (Mod.Busy) yield return null;
            yield return Frames(2);
            yield return Point(Over(_all[0]) + by);
            yield return Press(false);
            yield return Slow();
            Check((Things.At(_all[0]) - was).magnitude > 15f, "a press is not lost while the mod is busy: " + (Things.At(_all[0]) - was));
            yield return Undone(before, "the press");

            // A hand that shakes in a quick click moves nothing.
            Mod.Select(new InstanceID[0]);
            yield return Point(Over(_plain));
            Input.Down = true;
            yield return null;
            Input.mousePosition += new Vector3(7f * UiKit.ScreenScale, 0f);
            yield return null;
            Input.Down = false;
            yield return Slow();
            Check(Only(_plain) && Differ(before, Look(), 0f, true) == "", "a quick click with a shaking hand only selects: " + Chosen + " " + Differ(before, Look(), 0f, true));
            yield return Undone(before, "everything");
        }

        /// <summary>What TM:PE does in PublishSegmentChanges.</summary>
        private static void Counted()
        {
            NetSegment[] roads = NetManager.instance.m_segments.m_buffer;
            for (int s = 1; s < roads.Length; s++) if ((roads[s].m_flags & NetSegment.Flags.Created) != 0) { roads[s].m_modifiedIndex = SimulationManager.instance.m_currentBuildIndex++; roads[s].m_buildIndex++; }
        }

        private static Bezier3 Line(InstanceID road)
        {
            NetSegment s = NetManager.instance.m_segments.m_buffer[road.NetSegment];
            Bezier3 b = new Bezier3 { a = NetManager.instance.m_nodes.m_buffer[s.m_startNode].m_position, d = NetManager.instance.m_nodes.m_buffer[s.m_endNode].m_position };
            NetSegment.CalculateMiddlePoints(b.a, s.m_startDirection, b.d, s.m_endDirection, true, true, out b.b, out b.c);
            return b;
        }

        /// <summary>A small move of the mouse never makes the road jump.</summary>
        private void Smooth()
        {
            Vector3 a = new Vector3(0f, 0f, 0f), d = new Vector3(90f, 0f, 0f);
            float worst = 0f;
            string where = "";
            foreach (Vector3 bend in new Vector3[] { new Vector3(45f, 0f, 0f), new Vector3(60f, 0f, 30f) })
                foreach (float at in new float[] { 5f, 30f, 45f, 80f })
                    for (int way = 0; way < 12; way++)
                    {
                        Grab g = new Grab(a, d, bend, new Vector3(at, 0f, 0f));
                        Vector3 dir = new Vector3(Mathf.Cos(way * 0.5236f), 0f, Mathf.Sin(way * 0.5236f)), last = Middle(a, d, bend);
                        for (float far = 0.5f; far <= 60f; far += 0.5f)
                        {
                            Motion m = g.To(new Motion(dir.x * far, 0f, dir.z * far, 0f));
                            Check(!float.IsNaN(m.X + m.Z), "the bend is a number");
                            Vector3 now = Middle(a, d, bend + new Vector3(m.X, 0f, m.Z));
                            if ((now - last).magnitude > worst) { worst = (now - last).magnitude; where = "bend " + bend + " held " + at + " way " + way + " far " + far; }
                            last = now;
                        }
                    }
            Note("The largest jump of a road for half a metre of the mouse is " + worst.ToString("0.00") + " m, " + where);
            Check(worst < 1.5f, "no jumps in the middle of a road: " + worst + ", " + where);
        }

        private static Vector3 Middle(Vector3 a, Vector3 d, Vector3 bend)
        {
            Bezier3 b = new Bezier3 { a = a, d = d };
            NetSegment.CalculateMiddlePoints(a, (bend - a).normalized, d, (bend - d).normalized, true, true, out b.b, out b.c);
            return b.Position(0.5f);
        }

        /// <summary>How far a road is from straight: the largest sine between one of its ends and the line from node to node.</summary>
        private static float Crooked(InstanceID road)
        {
            NetSegment s = NetManager.instance.m_segments.m_buffer[road.NetSegment];
            Vector3 line = NetManager.instance.m_nodes.m_buffer[s.m_endNode].m_position - NetManager.instance.m_nodes.m_buffer[s.m_startNode].m_position;
            line.y = 0f;
            line.Normalize();
            return Mathf.Max(Mathf.Abs(line.x * s.m_startDirection.z - line.z * s.m_startDirection.x), Mathf.Abs(line.x * s.m_endDirection.z - line.z * s.m_endDirection.x));
        }

        /// <summary>Takes changes back until no move is left, and looks at the city.</summary>
        private IEnumerator Undone(Dictionary<string, float[]> before, string what)
        {
            for (int i = 0; i < 6 && Differ(before, Look(), 0f, true) != ""; i++) { Mod.Undo(); yield return Rest(); }
            Check(Differ(before, Look(), 0f, true) == "", what + " is taken back exactly: " + Differ(before, Look(), 0f, true));
            Restore(before);
            yield return Rest();
        }

        private IEnumerator Turning()
        {
            Dictionary<string, float[]> before = Look();
            Mod.Select(new InstanceID[] { _whole });
            float angle = Things.Angle(_whole);
            yield return Point(City.Land(-250f, -20f));
            Input.RightDown = true;
            yield return Frames(2);
            Input.mousePosition += new Vector3(City.Eye.pixelWidth / 1.2f / 8f, 0f);
            yield return Frames(3);
            Input.RightDown = false;
            yield return Rest();
            Check(Mathf.Abs(Mathf.DeltaAngle((Things.Angle(_whole) - angle) * Mathf.Rad2Deg, 45f)) < 0.5f, "the right button turns an eighth: " + (Things.Angle(_whole) - angle) * Mathf.Rad2Deg);
            Mod.Undo();
            yield return Rest();
            Check(Differ(before, Look(), 0f, true) == "", "taken back: " + Differ(before, Look(), 0f, true));
            Input.RightDown = true; yield return Frames(2); Input.RightDown = false; yield return Frames(2);
            Check(Mod.Selection.Count == 0 && Mod.Mode == Mode.Move, "a right click selects nothing");
            Input.RightDown = true; yield return Frames(2); Input.RightDown = false; yield return Frames(2);
            Check(Mod.Mode == Mode.None, "one more puts the tool away");
            if (Mod.Mode != Mode.Move) Mod.Use(Mode.Move);
            yield return Frames(2);
        }

        private IEnumerator Pressing()
        {
            Dictionary<string, float[]> before = Look();
            Mod.Select(new InstanceID[] { _all[0] });
            Vector3 at = Things.At(_all[0]);
            yield return Shortcut(KeyCode.PageUp);
            yield return Shortcut(KeyCode.LeftShift, KeyCode.PageUp);
            yield return Rest();
            float up = Things.At(_all[0]).y - at.y;
            Check(Mathf.Abs(up - 1.125f) < 0.03f && PropManager.instance.m_props.m_buffer[_all[0].Prop].FixedHeight, "Page Up lifts, and with shift eight times as much: " + up);
            yield return Shortcut(KeyCode.RightArrow);
            yield return Rest();
            Check(Mathf.Abs(Things.At(_all[0]).x - at.x - 2f) < 0.3f, "the arrows move: " + (Things.At(_all[0]) - at));
            IStep last = Colors.Steps.Last;
            Mod.Undo();
            yield return Rest();
            Check(last is MoveStep && Differ(before, Look(), 0f, true) == "", "keys right after each other are one change: " + Differ(before, Look(), 0f, true));
        }

        protected UIPanel Root { get { return UIView.Find<UIPanel>(Window.RootName); } }
        protected UIButton Button(string text) { foreach (UIButton b in All<UIButton>(Root)) if (b.text == text) return b; throw new Exception("There is no button " + text); }
        /// <summary>The line at the bottom of the window.</summary>
        protected string Help { get { UILabel help = null; foreach (UILabel x in All<UILabel>(Root)) if (help == null || Place(x).yMin > Place(help).yMin) help = x; return help.text; } }

        private IEnumerator Lists()
        {
            yield return PointAway();
            yield return Frames(3);
            string cut = "";
            Rect all = Place(Root), screen = new Rect(-1f, -1f, Stage.View.GetScreenResolution().x + 2f, Stage.View.GetScreenResolution().y + 2f);
            foreach (UILabel l in All<UILabel>(Root)) if (!Fits(l, l.text)) cut += " | " + l.text;
            foreach (UIButton b in All<UIButton>(Root)) if (!Fits(b, b.text)) cut += " | " + b.text;
            foreach (UIComponent c in All<UIComponent>(Root))
            {
                Rect r = Place(c);
                bool shadow = c is UISlicedSprite && ((UISlicedSprite)c).spriteName == UiKit.Shadow;
                if (!shadow && (r.xMin < all.xMin - 0.6f || r.xMax > all.xMax + 0.6f || r.yMin < all.yMin - 0.6f || r.yMax > all.yMax + 0.6f)) cut += " | " + c.GetType().Name + " at " + r;
            }
            UILabel help = null;
            foreach (UILabel x in All<UILabel>(Root)) if (help == null || Place(x).yMin > Place(help).yMin) help = x;
            foreach (string text in new string[] { Text.MoveHelp, "12345 things. " + Text.MoveMore, Text.OnlyHelp, Text.EverythingHelp, string.Format(Text.UnderHelp, "Alt+U"), Text.FollowHelp, Text.PartsHelp, Text.ObjectsHelp, Text.OnlyObjects, string.Format(Text.DidSaveRest, "A name of an ordinary length"), Text.HistoryHelp, Text.RedoHelp, Text.UndoHelp, Text.SnapHelp, Text.JoinHelp, Text.LevelHelp, Text.GroundHelp, Text.SlopeHelp, Text.LineHelp, Text.EachHelp, Text.TogetherHelp, Text.ChanceHelp, Text.MirrorHelp, Text.AskHeight, Text.AskFirst, Text.AskSecond, Text.AskAngle, Text.AskMirror, Text.NoLevel, Text.NoGround, Text.NoSlope, Text.NoLine, Text.NoTurn,
                Text.FilesHelp, Text.SaveHelp, Text.FileNameHelp, Text.LoadHelp, Text.RemoveHelp, Text.BadName, Text.SureSave, Text.CannotSave, Text.CannotLoad, Text.CannotRemove, Text.Empty, Text.PropsElsewhere, string.Format(Text.SureRemove, "A name of an ordinary length"), string.Format(Text.DidSave, "A name of an ordinary length"), string.Format(Text.Failed, "12345 things") }) if (!Fits(help, text)) cut += " | " + text;
            Check(cut == "", "there is room for every text" + cut);
            UIButton trees = null, everything = null;
            foreach (UIButton b in All<UIButton>(Root)) { if (b.text == "Trees") trees = b; if (b.text == Text.Everything) everything = b; }
            yield return Point(trees);
            // As quick as a hand.
            Input.Down = true; yield return null; Input.Down = false; yield return null; Input.Down = true; yield return null; Input.Down = false; yield return Frames(3);
            Check(Now.Filter.Lets(Kind.Trees) && !Now.Filter.Lets(Kind.Props) && !Now.Filter.Lets(Kind.Buildings), "a double click leaves only trees: " + Now.Filter.Wanted);
            yield return Shoot("4 only trees");
            yield return Click(everything);
            Check(Now.Filter.Wanted == Kind.All, "All turns everything on: " + Now.Filter.Wanted);
            yield return PointAway();
            Check(all.yMin >= screen.yMin && all.yMax <= screen.yMax, "the window is on the screen: " + all + " in " + screen);
            yield return Shoot("4 window");

            // Go back to an older line, and forward again.
            Dictionary<string, float[]> before = Look();
            List<Dictionary<string, float[]>> looks = new List<Dictionary<string, float[]>>();
            List<IStep> steps = new List<IStep>();
            for (int i = 0; i < 3; i++)
            {
                yield return Step(new InstanceID[] { _all[i], _plain }, new Motion(10f + i, 0f, 5f, 0.2f), true);
                looks.Add(Look()); steps.Add(Colors.Steps.Last);
            }
            Mod.GoTo(steps[0]);
            yield return Rest();
            Check(Differ(looks[0], Look(), 0f, true) == "", "a line in the list goes back to it: " + Differ(looks[0], Look(), 0f, true));
            Mod.GoTo(steps[2]);
            yield return Rest();
            Check(Differ(looks[2], Look(), 0f, true) == "", "and forward: " + Differ(looks[2], Look(), 0f, true));
            for (int i = 0; i < 3; i++) Mod.Undo();
            yield return Rest();
            Check(Differ(before, Look(), 0f, true) == "", "and all the way back: " + Differ(before, Look(), 0f, true));
        }

        /// <summary>A move with exact numbers, as the tool makes them.</summary>
        protected IEnumerator Step(InstanceID[] ids, Motion m, bool follow)
        {
            Mod.Selection.Set(ids);
            MoveStep s = new MoveStep(Mod.Selection.All);
            // On the way there, as with a mouse.
            s.Want(new Motion(m.X * 0.3f, m.Y, m.Z * 0.6f, m.Angle * 0.5f), follow);
            yield return null;
            s.Want(m, follow);
            Mod.Moved(s);
            yield return Rest();
            Check(s.Failed == 0, "nothing fails");
        }

        private IEnumerator Zones()
        {
            NetSegment s = NetManager.instance.m_segments.m_buffer[_zoned.NetSegment];
            ZoneBlock[] blocks = ZoneManager.instance.m_blocks.m_buffer;
            Check(s.m_blockStartLeft != 0 && s.m_blockStartRight != 0, "a road in the test has squares for houses");
            blocks[s.m_blockStartLeft].m_zone1 = 0x2222; blocks[s.m_blockStartRight].m_zone2 = 0x4444;
            Vector3 was = blocks[s.m_blockStartLeft].m_position;
            yield return Step(new InstanceID[] { _zoned, Node(s.m_startNode), Node(s.m_endNode) }, new Motion(30f, 0f, 14f, 0.4f), true);
            s = NetManager.instance.m_segments.m_buffer[_zoned.NetSegment];
            Check(blocks[s.m_blockStartLeft].m_zone1 == 0x2222 && blocks[s.m_blockStartRight].m_zone2 == 0x4444 && (blocks[s.m_blockStartLeft].m_position - was).magnitude > 10f, "the squares move along, and keep what is painted on them");
            Mod.Undo();
            yield return Rest();
            s = NetManager.instance.m_segments.m_buffer[_zoned.NetSegment];
            Check(blocks[s.m_blockStartLeft].m_zone1 == 0x2222 && blocks[s.m_blockStartRight].m_zone2 == 0x4444 && (blocks[s.m_blockStartLeft].m_position - was).magnitude < 0.1f, "and come back");
            Check(NetTool.m_zoneGridFlags == NetSegment.Flags2.ZoneNone, "the choice for new roads is left alone");
        }

        // With the real Move It

        /// <summary>The same move, made by Move It's own code.</summary>
        private TransformAction Theirs(InstanceID[] ids, Motion m, bool follow, Vector3 middle)
        {
            HashSet<Instance> all = new HashSet<Instance>();
            foreach (InstanceID id in ids) all.Add(id);
            MoveIt.Action.selection = all;
            TransformAction t = new TransformAction { moveDelta = new Vector3(m.X, m.Y, m.Z), angleDelta = m.Angle, followTerrain = follow };
            
            // It turns around the middle of the bounds, with the size of everything in them. Ours takes the places alone.
            t.center = middle;
            t.Do();
            return t;
        }

        private IEnumerator LikeMoveIt()
        {
            InstanceID[] props = _all.GetRange(0, 6).ToArray(), trees = _all.GetRange(6, 4).ToArray();
            NetSegment main = NetManager.instance.m_segments.m_buffer[_straight.NetSegment], bent = NetManager.instance.m_segments.m_buffer[_bent.NetSegment];
            InstanceID[][] sets = {
                props, trees, new InstanceID[] { _plain }, new InstanceID[] { _whole }, new InstanceID[] { _plain, _whole, _all[0], _all[7] },
                new InstanceID[] { Node(main.m_startNode) }, new InstanceID[] { Node(main.m_startNode), Node(main.m_endNode), _straight },
                new InstanceID[] { Node(bent.m_startNode) }, new InstanceID[] { _bent }, new InstanceID[] { Node(bent.m_startNode), Node(bent.m_endNode), _bent }, _all.ToArray()
            };
            string[] names = { "props", "trees", "a house", "a building with parts", "a mixture", "a node", "a road with its nodes", "the end of a bend", "a bend", "a bend with its nodes", "everything" };
            // The last one goes up the hill in the north.
            Motion[] moves = { new Motion(23f, 0f, -11f, 0f), new Motion(0f, 0f, 0f, 0.7f), new Motion(-31f, 0f, 17f, -1.9f), new Motion(12f, 0f, 260f, 0.3f), new Motion(0f, 6f, 0f, 0f) };
            yield return Step(new InstanceID[] { _whole }, new Motion(5f, 6f, 0f, 0f), true);
            Check(Mathf.Abs(Things.At(_whole).y - Things.At(_part).y) < 0.001f && Mathf.Abs(Things.At(_whole).y - 66f) < 0.01f, "a part that has no height of its own is lifted too: " + Things.At(_part).y);
            Mod.Undo();
            yield return Rest();
            // Move It leaves such a part on the ground. With the mark it takes it along, and most parts have it.
            BuildingManager.instance.m_buildings.m_buffer[_part.Building].m_flags |= Building.Flags.FixedHeight;
            for (int i = 0; i < sets.Length; i++)
            {
                for (int j = 0; j < moves.Length; j++)
                {
                    // Move It leaves the height of props and trees to other mods.
                    if (moves[j].Y != 0f && (i < 2 || names[i] == "a mixture" || names[i] == "everything")) continue;
                    for (int follow = 0; follow < 2; follow++)
                    {
                        Dictionary<string, float[]> start = Look();
                        yield return Step(sets[i], moves[j], follow == 1);
                        IStep last = Colors.Steps.Last;
                        Dictionary<string, float[]> ours = Look();
                        Mod.Undo();
                        yield return Rest();
                        string back = Differ(start, Look(), 0f, true);
                        TransformAction t = Theirs(sets[i], moves[j], follow == 1, ((MoveStep)last).Middle);
                        yield return Frames(3);
                        Dictionary<string, float[]> theirs = Look();
                        t.Undo();
                        yield return Frames(3);
                        string theirBack = Differ(start, Look(), 0.05f, false), same = Differ(ours, theirs, 0.05f, false);
                        string what = names[i] + ", move " + j + (follow == 1 ? ", over the land" : ", own height");
                        Check(back == "", what + " is put back exactly: " + back);
                        Check(same == "", what + " ends where Move It puts it: " + same);
                        if (theirBack != "") Note("Move It itself does not put back " + what + ": " + theirBack);
                        // The next round starts from the same city, whatever Move It left.
                        Restore(start);
                        if (City.Errors.Count > 0) yield break;
                    }
                }
            }
        }

        protected void Restore(Dictionary<string, float[]> to)
        {
            foreach (KeyValuePair<string, float[]> k in to)
            {
                string[] name = k.Key.Split(' ');
                int i = int.Parse(name[1]);
                float[] v = k.Value;
                if (name[0] == "house") { Building.Flags f = BuildingManager.instance.m_buildings.m_buffer[i].m_flags; BuildingManager.instance.m_buildings.m_buffer[i].m_flags = v[5] != 0f ? f | Building.Flags.FixedHeight : f & ~Building.Flags.FixedHeight; }
                if (name[0] == "road") { NetManager.instance.m_segments.m_buffer[i].m_startDirection = new Vector3(v[0], v[1], v[2]); NetManager.instance.m_segments.m_buffer[i].m_endDirection = new Vector3(v[3], v[4], v[5]); }
                if (name[0] == "node" && NetManager.instance.m_nodes.m_buffer[i].m_position != new Vector3(v[0], v[1], v[2])) NetManager.instance.MoveNode((ushort)i, new Vector3(v[0], v[1], v[2]));
                if (name[0] == "prop") PropManager.instance.m_props.m_buffer[i].FixedHeight = v[5] != 0f;
                if (name[0] == "tree") TreeManager.instance.m_trees.m_buffer[i].FixedHeight = v[3] != 0f;
            }
        }

        // Harder things

        private IEnumerator Many()
        {
            Dictionary<string, float[]> start = Look();
            System.Random dice = new System.Random(7);
            List<Dictionary<string, float[]>> looks = new List<Dictionary<string, float[]>>();
            int first = Colors.Steps.List.Count;
            string lost = "";
            for (int i = 0; i < 40; i++)
            {
                List<InstanceID> some = _all.FindAll(delegate { return dice.Next(4) == 0; });
                if (some.Count == 0) some.Add(_whole);
                Mod.Selection.Set(some);
                MoveStep s = new MoveStep(Mod.Selection.All);
                s.Want(new Motion(dice.Next(-60, 60), dice.Next(3) == 0 ? dice.Next(-3, 9) : 0f, dice.Next(-60, 60), dice.Next(2) == 0 ? (float)dice.NextDouble() * 6f : 0f), dice.Next(3) != 0);
                Mod.Moved(s);
                yield return Frames(2);
                looks.Add(Look());
                if (lost == "") lost = Lost();
                string e = s.TakeError();
                if (e != null) { Check(false, "random move " + i + ": " + e); yield break; }
            }
            Check(lost == "", "no building is lost in 40 random moves: " + lost);
            string wrong = "";
            for (int i = 39; i >= 0; i--)
            {
                Mod.Undo();
                yield return Frames(2);
                string d = Differ(i == 0 ? start : looks[i - 1], Look(), 0f, true);
                if (d != "" && wrong == "") wrong = "step " + i + ": " + d;
            }
            Check(wrong == "", "40 random moves are taken back one by one, exactly: " + wrong);
            for (int i = 0; i < 40; i++) { Mod.Redo(); yield return null; }
            yield return Rest();
            Check(Differ(looks[39], Look(), 0f, true) == "", "and all done again: " + Differ(looks[39], Look(), 0f, true));
            for (int i = 0; i < 40; i++) Mod.Undo();
            yield return Rest();
            Check(Differ(start, Look(), 0f, true) == "" && Lost() == "", "and back at once: " + Differ(start, Look(), 0f, true) + Lost());
        }

        /// <summary>Things leave the city between the move and the undo, and others get their numbers.</summary>
        private IEnumerator Gone()
        {
            InstanceID a = _all[4], b = _all[5];
            yield return Step(new InstanceID[] { a, b, _plain }, new Motion(20f, 0f, -30f, 0f), true);
            PropManager.instance.ReleaseProp(a.Prop);
            ushort other = SelectTest.Prop(_bench, City.Land(150f, -150f));
            BuildingManager.instance.ReleaseBuilding(_plain.Building);
            yield return Frames(3);
            Vector3 stays = PropManager.instance.m_props.m_buffer[other].Position;
            Mod.Undo();
            yield return Rest();
            Check(PropManager.instance.m_props.m_buffer[other].Position == stays, "a new prop with an old number is left alone (" + (other == a.Prop ? "same number" : "another number") + ")");
            Check(Mathf.Abs(Things.At(b).x - 60f) < 0.3f && Mod.Selection.Count >= 1, "the ones that are left come back: " + Things.At(b));
            PropManager.instance.ReleaseProp(other);
            yield return Frames(3);
        }

        private IEnumerator Speed()
        {
            yield return PointAway();
            List<InstanceID> all = new List<InstanceID>();
            for (int i = 0; i < 5000; i++) all.Add(Prop(SelectTest.Prop(_bench, City.Land(-800f + i % 100 * 8f, -900f + i / 100 * 8f))));
            for (int i = 0; i < 1000; i++) all.Add(House(City.House(_house, City.Land(100f + i % 40 * 16f, -900f + i / 40 * 16f), 0f)));
            City.Finish();
            Dictionary<string, float[]> start = Look();
            Mod.Selection.Set(all);
            MoveStep s = new MoveStep(Mod.Selection.All);
            System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
            City.Step();
            double look = clock.Elapsed.TotalMilliseconds, move = 0, theirs = 0;
            City.StepsAlone = false;
            clock.Reset(); clock.Start();
            for (int i = 0; i < 5; i++) City.Step();
            double empty = clock.Elapsed.TotalMilliseconds / 5;
            for (int i = 1; i <= 5; i++)
            {
                s.Want(new Motion(i * 4f, 0f, i * 2f, 0f), true);
                clock.Reset(); clock.Start();
                City.Step();
                move += clock.Elapsed.TotalMilliseconds / 5;
            }
            Mod.Moved(s);
            // Drawing the frames, for the whole selection and from two places.
            RenderManager.CameraInfo view = (RenderManager.CameraInfo)typeof(City).GetField("_view", Hidden).GetValue(City);
            for (int far = 0; far < 2; far++)
            {
                City.Look(far == 0 ? new Vector3(-400f, City.Ground, -700f) : new Vector3(1500f, City.Ground, 1500f), far == 0 ? 900f : 300f, 60f, 0f);
                yield return Frames(3);
                clock.Reset(); clock.Start();
                for (int i = 0; i < 10; i++) City.Tools.CurrentTool.RenderOverlay(view);
                Note("Drawing the frames takes " + (clock.Elapsed.TotalMilliseconds / 10).ToString("0.00") + " ms " + (far == 0 ? "with all of them in sight." : "with none of them in sight."));
            }
            City.StepsAlone = true;
            Dictionary<string, float[]> ours = Look();
            yield return Rest();
            Mod.Undo();
            yield return Rest();
            Check(Differ(start, Look(), 0f, true) == "", "6,000 things come back: " + Differ(start, Look(), 0f, true));
            // The same with the mouse, and the line it leaves in the file.
            City.Look(new Vector3(-400f, City.Ground, -700f), 520f, 60f, 0f);
            yield return Frames(3);
            InstanceID held = all[2050];
            yield return Drag(Over(held), Over(held) + new Vector3(20f, 0f, 10f));
            yield return Press(false);
            yield return Wait(3.4f);
            string file = CS1Select.Speed.FilePath, line = File.Exists(file) ? File.ReadAllText(file).Trim() : "nothing";
            Check(line.Contains("  6000 things.") && line.Split('\n').Length == 1, "a large drag is written down once: " + line);
            Note(line);
            Mod.Undo();
            yield return Rest();
            Check(Differ(start, Look(), 0f, true) == "", "and comes back: " + Differ(start, Look(), 0f, true));
            HashSet<Instance> chosen = new HashSet<Instance>();
            foreach (InstanceID id in all) chosen.Add(id);
            MoveIt.Action.selection = chosen;
            clock.Reset(); clock.Start();
            TransformAction t = new TransformAction { followTerrain = true };
            double their = clock.Elapsed.TotalMilliseconds;
            City.StepsAlone = false;
            for (int i = 1; i <= 5; i++)
            {
                t.moveDelta = new Vector3(i * 4f, 0f, i * 2f);
                clock.Reset(); clock.Start();
                t.Do();
                // It moves the props in the next step, as ours does with everything.
                City.Step();
                theirs += clock.Elapsed.TotalMilliseconds / 5;
            }
            City.StepsAlone = true;
            string same = Differ(ours, Look(), 0.05f, false);
            Check(same == "", "6,000 things end where Move It puts them: " + same);
            t.Undo();
            Note("6,000 things: remembering them takes " + look.ToString("0.0") + " ms (Move It " + their.ToString("0.0") + "), and one move " + move.ToString("0.0") + " ms (Move It " + theirs.ToString("0.0") + "). A step without anything takes " + empty.ToString("0.0") + ". The work on the land around them is left out for both.");
            yield return Frames(3);
        }
    }
}
