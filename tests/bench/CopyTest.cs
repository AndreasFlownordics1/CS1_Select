using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using ColossalFramework.UI;
using CS1Select;
using MoveIt;
using MoveItIntegration;
using UnityEngine;
using Input = CS1Select.Input;
using Motion = CS1Select.Motion;
using Things = CS1Select.Things;

namespace Bench
{
    /// <summary>Another mod, that knows something about everything in the city. It checks how it is asked.</summary>
    /// <summary>Gives a copy the exact place of the first one, as CS1_PropTreeControl does.</summary>
    public class Puller : MoveItIntegrationBase
    {
        public class Factory : IMoveItIntegrationFactory { public MoveItIntegrationBase GetInstance() { return new Puller(); } }
        public static bool On;
        public static int Pulls;
        public override string ID { get { return "Puller"; } }
        public override Version DataVersion { get { return new Version(1, 0); } }
        public override string Encode64(object record) { return null; }
        public override object Decode64(string data, Version version) { return null; }
        public override object Copy(InstanceID id) { return On && (id.Type == InstanceType.Prop || id.Type == InstanceType.Tree) ? (object)Things.At(id) : null; }
        public override void Paste(InstanceID id, object record, Dictionary<InstanceID, InstanceID> map)
        {
            Vector3 at = (Vector3)record;
            Pulls++;
            if (id.Type == InstanceType.Prop) PropManager.instance.m_props.m_buffer[id.Prop].Position = at; else TreeManager.instance.m_trees.m_buffer[id.Tree].Position = at;
        }
    }

    public class Neighbour : MoveItIntegrationBase
    {
        public class Factory : IMoveItIntegrationFactory { public MoveItIntegrationBase GetInstance() { return One; } }

        private class Record { public InstanceID Of; public string Text; public List<InstanceID> Tied; }

        public static readonly Neighbour One = new Neighbour();
        public static readonly Dictionary<InstanceID, string> Known = new Dictionary<InstanceID, string>();
        public static readonly List<string> Wrong = new List<string>();
        public static int Copies, Pastes;
        /// <summary>The thread that draws. The simulation has one of its own while this is checked.</summary>
        public static int Draws;
        public static bool Two;

        public override string ID { get { return "Neighbour"; } }
        public override Version DataVersion { get { return new Version(1, 0); } }
        public override string Encode64(object record)
        {
            Record r = (Record)record;
            if (r == null) return null;
            return r.Of.RawData + ";" + r.Text + ";" + string.Join(",", r.Tied.ConvertAll(delegate(InstanceID i) { return i.RawData.ToString(); }).ToArray());
        }

        public override object Decode64(string data, Version version)
        {
            if (Thread.CurrentThread.ManagedThreadId != Draws) Blame("asked to read in the simulation");
            if (version != DataVersion) Blame("got the wrong version");
            string[] w = data.Split(';');
            Record r = new Record { Of = new InstanceID { RawData = uint.Parse(w[0]) }, Text = w[1], Tied = new List<InstanceID>() };
            foreach (string s in w[2].Split(',')) if (s != "") r.Tied.Add(new InstanceID { RawData = uint.Parse(s) });
            return r;
        }

        private static void Blame(string what) { if (Wrong.Count < 6 && !Wrong.Contains(what)) Wrong.Add(what); }

        public override object Copy(InstanceID id)
        {
            Copies++;
            if (Thread.CurrentThread.ManagedThreadId != Draws) Blame("asked in the simulation");
            if (!Things.There(id)) Blame("asked about something that is gone");
            string text;
            if (!Known.TryGetValue(id, out text)) return null;
            return new Record { Of = id, Text = text, Tied = Junctions(id) };
        }

        /// <summary>For a node, all its roads. For a road, its ends, all the roads there, and its lanes. TM:PE needs all of them.</summary>
        private static List<InstanceID> Junctions(InstanceID id)
        {
            List<InstanceID> all = new List<InstanceID>();
            List<ushort> nodes = new List<ushort>();
            if (id.Type == InstanceType.NetNode) nodes.Add(id.NetNode);
            if (id.Type == InstanceType.NetSegment)
            {
                NetSegment s = NetManager.instance.m_segments.m_buffer[id.NetSegment];
                nodes.Add(s.m_startNode); nodes.Add(s.m_endNode);
            }
            foreach (ushort n in nodes)
            {
                all.Add(new InstanceID { NetNode = n });
                for (int i = 0; i < 8; i++)
                {
                    ushort s = NetManager.instance.m_nodes.m_buffer[n].GetSegment(i);
                    if (s == 0) continue;
                    all.Add(new InstanceID { NetSegment = s });
                    for (uint l = NetManager.instance.m_segments.m_buffer[s].m_lanes; l != 0; l = NetManager.instance.m_lanes.m_buffer[l].m_nextLane) all.Add(new InstanceID { NetLane = l });
                }
            }
            return all;
        }

        /// <summary>When something comes back, everything it was tied to is known.</summary>
        public static bool Whole;

        public static readonly Dictionary<InstanceID, float[]> Mirrored = new Dictionary<InstanceID, float[]>();

        public override void Mirror(InstanceID to, object record, Dictionary<InstanceID, InstanceID> map, float turned, float mirror) { Mirrored[to] = new float[] { turned, mirror }; Paste(to, record, map); }

        public override void Paste(InstanceID to, object record, Dictionary<InstanceID, InstanceID> map)
        {
            Pastes++;
            if (Two && Thread.CurrentThread.ManagedThreadId == Draws) Blame("given in the thread that draws");
            Record r = (Record)record;
            InstanceID mapped;
            if (!map.TryGetValue(r.Of, out mapped) || mapped != to) Blame("the map does not lead to the new one");
            if (Whole) foreach (InstanceID t in r.Tied)
            {
                if (!map.TryGetValue(t, out mapped)) { Blame("the map has no " + t.Type + " for a " + to.Type); continue; }
                if (t.Type == InstanceType.NetLane) { if (NetManager.instance.m_lanes.m_buffer[mapped.NetLane].m_flags == 0) Blame("a lane in the map is gone"); }
                else if (!Things.There(mapped)) Blame("a " + t.Type + " in the map is gone");
            }
            Known[to] = r.Text;
        }
    }

    /// <summary>
    /// Copies and deletes with the mouse and the keys, and gives the same work to the real Move It. Taking it back has to give exactly the city
    /// from before, and with the same numbers, names and marks.
    /// </summary>
    public class CopyTest : MoveTest
    {
        protected BuildingInfo _station;
        protected InstanceID _stop;

        protected override IEnumerator Play()
        {
            Build();
            More();
            CityData data = new CityData();
            data.OnCreated(new SelectTest.CityFile());
            data.OnLoadData();
            yield return StartMod();
            Neighbour.Draws = Thread.CurrentThread.ManagedThreadId;
            Colors.Store[_all[2].Prop] = 0x123456;
            Others.Add(typeof(Neighbour.Factory));
            Check(Others.Count == 1, "another mod is found");
            City.Look(new Vector3(110f, City.Ground, 0f), 520f, 50f, 0f);
            Mod.Use(Mode.Move);
            yield return Deleting();
            yield return Hands();
            yield return Pasting();
            yield return Junction();
            yield return Together();
            yield return Threads();
            SelectTest.WakeMoveIt();
            yield return LikeMoveIt();
            yield return Speed();
            yield return StopMod();
            Check(!Work.Busy, "nothing is left when the city closes");
        }

        /// <summary>What a player can have decided about things, and a building that comes with a road.</summary>
        protected void More()
        {
            _station = Stage.Buildings.Find(delegate(BuildingInfo b) { return b != _house && b.m_paths == null | (b.m_paths != null && b.m_paths.Length == 0); });
            if (_station == null) _station = Stage.Buildings.Find(delegate(BuildingInfo b) { return b != _house; });
            _station.m_paths = new BuildingInfo.PathInfo[] { new BuildingInfo.PathInfo { m_netInfo = _road, m_finalNetInfo = _road, m_nodes = new Vector3[] { new Vector3(-30f, 0f, -30f), new Vector3(0f, 0f, -30f), new Vector3(30f, 0f, -30f) } } };
            _stop = House(City.House(_station, City.Land(-160f, -90f), 0f));
            City.Finish();
            NetNode[] nodes = NetManager.instance.m_nodes.m_buffer;
            NetSegment[] roads = NetManager.instance.m_segments.m_buffer;
            ushort inner = BuildingManager.instance.m_buildings.m_buffer[_stop.Building].m_netNode;
            Check(inner != 0, "the station has a road of its own");
            // A road of the player's, from the station.
            if (inner != 0)
            {
                ushort end = inner;
                for (ushort k = inner; k != 0; k = nodes[k].m_nextBuildingNode) if (nodes[k].m_position.x > nodes[end].m_position.x) end = k;
                ushort far = City.Node(_road, City.Land(-100f, -120f));
                Vector3 way = nodes[far].m_position - nodes[end].m_position;
                City.Segment(_road, end, far, way, -way);
            }
            City.Finish();
            BuildingManager.instance.m_buildings.m_buffer[_plain.Building].m_level = 3;
            BuildingManager.instance.m_buildings.m_buffer[_plain.Building].m_productionRate = 77;
            BuildingManager.instance.m_buildings.m_buffer[_plain.Building].m_flags |= Building.Flags.Historical | Building.Flags.CustomName;
            InstanceManager.instance.SetName(_plain, "The house of Ada");
            roads[_straight.NetSegment].m_flags |= NetSegment.Flags.CustomName | NetSegment.Flags.YieldStart;
            InstanceManager.instance.SetName(_straight, "Long Lane");
            nodes[City.NodeAt(_road, City.Land(-80f, 0f))].m_flags |= NetNode.Flags.CustomTrafficLights | NetNode.Flags.TrafficLights;
            ZoneBlock[] blocks = ZoneManager.instance.m_blocks.m_buffer;
            NetSegment z = roads[_zoned.NetSegment];
            blocks[z.m_blockStartLeft].m_zone1 = 0x2222; blocks[z.m_blockStartRight].m_zone2 = 0x4444;
            _all.Add(_zoned); _all.Add(Node(z.m_startNode)); _all.Add(Node(z.m_endNode)); _all.Add(_stop);
        }

        // What the city looks like, all of it

        protected static Dictionary<string, string> Portrait()
        {
            Dictionary<string, string> all = new Dictionary<string, string>();
            Building[] b = BuildingManager.instance.m_buildings.m_buffer;
            const Building.Flags own = Building.Flags.Completed | Building.Flags.Active | Building.Flags.FixedHeight | Building.Flags.Historical | Building.Flags.Untouchable | Building.Flags.CustomName;
            for (int i = 1; i < b.Length; i++)
            {
                if (b[i].m_flags == 0) continue;
                List<string> inside = new List<string>();
                for (ushort k = b[i].m_netNode; k != 0; k = NetManager.instance.m_nodes.m_buffer[k].m_nextBuildingNode) inside.Add(k.ToString());
                inside.Sort();
                all["house " + i] = b[i].Info.name + " " + (b[i].m_flags & own) + " level " + b[i].m_level + " rate " + b[i].m_productionRate + " part " + b[i].m_subBuilding + " of " + b[i].m_parentBuilding + " long " + b[i].Length + " nodes " + string.Join(",", inside.ToArray()) + " name " + InstanceManager.instance.GetName(House((ushort)i));
            }
            NetNode[] n = NetManager.instance.m_nodes.m_buffer;
            NetSegment[] s = NetManager.instance.m_segments.m_buffer;
            const NetNode.Flags marks = NetNode.Flags.Untouchable | NetNode.Flags.TrafficLights | NetNode.Flags.CustomTrafficLights | NetNode.Flags.End | NetNode.Flags.Middle | NetNode.Flags.Bend | NetNode.Flags.Junction;
            for (int i = 1; i < n.Length; i++)
            {
                if (n[i].m_flags == 0) continue;
                List<string> at = new List<string>();
                for (int j = 0; j < 8; j++) if (n[i].GetSegment(j) != 0) at.Add(n[i].GetSegment(j).ToString());
                at.Sort();
                all["node " + i] = n[i].Info.name + " " + (n[i].m_flags & marks) + " roads " + string.Join(",", at.ToArray()) + " up " + n[i].m_elevation + " pillar " + (n[i].m_building != 0);
            }
            for (int i = 1; i < s.Length; i++)
            {
                if (s[i].m_flags == 0) continue;
                string zones = "";
                foreach (ZoneBlock z in Around.Blocks((ushort)i)) zones += " " + z.RowCount + ":" + z.m_zone1.ToString("X") + ":" + z.m_zone2.ToString("X");
                all["road " + i] = s[i].Info.name + " " + (s[i].m_flags & (NetSegment.Flags.Untouchable | NetSegment.Flags.CustomName | NetSegment.Flags.Invert | NetSegment.Flags.YieldStart | NetSegment.Flags.YieldEnd)) + " from " + s[i].m_startNode + " to " + s[i].m_endNode + " zones" + zones + " seed " + s[i].m_nameSeed + " name " + InstanceManager.instance.GetName(Road((ushort)i));
            }
            PropInstance[] p = Props;
            for (int i = 1; i < p.Length; i++) if (p[i].m_flags != 0) all["prop " + i] = p[i].Info.name + " " + p[i].Single + " color " + Colors.Store[(uint)i];
            TreeInstance[] t = TreeManager.instance.m_trees.m_buffer;
            for (int i = 1; i < t.Length; i++) if (t[i].m_flags != 0) all["tree " + i] = t[i].Info.name + " " + t[i].Single;
            return all;
        }

        protected class City_ { public Dictionary<string, float[]> Places; public Dictionary<string, string> Rest; }
        protected City_ All_() { return new City_ { Places = Look(), Rest = Portrait() }; }

        protected static string Differ(City_ a, City_ b)
        {
            string all = "";
            int n = 0;
            foreach (KeyValuePair<string, string> k in a.Rest)
            {
                string other;
                if (!b.Rest.TryGetValue(k.Key, out other)) other = "is gone";
                if (other != k.Value && n++ < 3) all += "; " + k.Key + ": " + k.Value + " | " + other;
            }
            foreach (string k in b.Rest.Keys) if (!a.Rest.ContainsKey(k) && n++ < 3) all += "; " + k + " is new: " + b.Rest[k];
            string places = Differ(a.Places, b.Places, 0f, true);
            return n == 0 ? places : n + " are not the same" + all + (places == "" ? "" : "; places: " + places);
        }

        protected IEnumerator Done()
        {
            // By the clock. When the computer is busy, the simulation gets less time than the drawing.
            for (float until = Time.realtimeSinceStartup + 10f; Time.realtimeSinceStartup < until;) { yield return null; if (!Mod.Busy) break; }
            if (Mod.Busy) throw new Exception("The work was never over.");
            MoveStep.Tick(true);
            yield return Frames(2);
        }

        protected void Same(City_ a, string what) { string d = Differ(a, All_()), l = Lost(); Check(d == "" && l == "", what + ": " + d + l); }

        protected InstanceID[][] Sets(out string[] names)
        {
            NetSegment main = NetManager.instance.m_segments.m_buffer[_straight.NetSegment], bent = NetManager.instance.m_segments.m_buffer[_bent.NetSegment], zoned = NetManager.instance.m_segments.m_buffer[_zoned.NetSegment];
            names = new string[] { "a prop", "props", "trees", "a house", "a building with parts", "a node", "a road", "a road with its nodes", "a bend with its nodes", "a road with squares", "a station", "a node inside a building", "a mixture", "everything" };
            return new InstanceID[][] {
                new InstanceID[] { _all[2] }, _all.GetRange(0, 6).ToArray(), _all.GetRange(6, 4).ToArray(), new InstanceID[] { _plain }, new InstanceID[] { _whole },
                new InstanceID[] { Node(main.m_startNode) }, new InstanceID[] { _straight }, new InstanceID[] { Node(main.m_startNode), Node(main.m_endNode), _straight },
                new InstanceID[] { Node(bent.m_startNode), Node(bent.m_endNode), _bent }, new InstanceID[] { _zoned, Node(zoned.m_startNode), Node(zoned.m_endNode) }, new InstanceID[] { _stop },
                new InstanceID[] { _inner }, new InstanceID[] { _plain, _whole, _all[0], _all[7], _straight }, _all.ToArray()
            };
        }

        protected IEnumerator Deleting()
        {
            string[] names;
            InstanceID[][] sets = Sets(out names);
            foreach (KeyValuePair<string, string> k in Portrait()) { string[] w = k.Key.Split(' '); uint i = uint.Parse(w[1]); Neighbour.Known[w[0] == "house" ? House((ushort)i) : w[0] == "node" ? Node((ushort)i) : w[0] == "road" ? Road((ushort)i) : w[0] == "prop" ? Prop((ushort)i) : Tree(i)] = k.Key; }
            Dictionary<InstanceID, string> known = new Dictionary<InstanceID, string>(Neighbour.Known);
            Neighbour.Whole = true;
            City_ start = All_();
            for (int i = 0; i < sets.Length; i++)
            {
                Mod.Selection.Set(sets[i]);
                Neighbour.Known.Clear();
                foreach (KeyValuePair<InstanceID, string> k in known) Neighbour.Known[k.Key] = k.Value;
                Mod.Delete();
                yield return Done();
                City_ less = All_();
                string left = "";
                foreach (InstanceID id in sets[i]) if (Things.There(id)) left += " " + id.Type + " " + id.Index;
                Check(left == "" && Mod.Selection.Count == 0, names[i] + " is deleted:" + left);
                Check(Lost() == "", "the game can find what is left: " + Lost());
                foreach (InstanceID id in new List<InstanceID>(Neighbour.Known.Keys)) if (!Things.There(id)) Neighbour.Known.Remove(id);
                Mod.Undo();
                yield return Done();
                Same(start, names[i] + " comes back exactly");
                Check(Only(sets[i]), names[i] + " is selected again: " + Chosen);
                string lost = "";
                foreach (KeyValuePair<InstanceID, string> k in known) { string t; if (!Neighbour.Known.TryGetValue(k.Key, out t) || t != k.Value) lost += " " + k.Value; }
                Check(lost == "", "the other mod has everything about " + names[i] + " again:" + lost);
                Mod.Redo();
                yield return Done();
                Same(less, names[i] + " is deleted again");
                Mod.Undo();
                yield return Done();
                Same(start, names[i] + " comes back once more");
                if (City.Errors.Count > 0) yield break;
            }
            Check(Neighbour.Wrong.Count == 0 && Neighbour.Pastes > 0, "the other mod is asked as it should be: " + string.Join(", ", Neighbour.Wrong.ToArray()));
            Neighbour.Whole = false;
        }

        // The mouse and the keys

        protected static HashSet<string> News(City_ before, City_ now)
        {
            HashSet<string> all = new HashSet<string>();
            foreach (string k in now.Rest.Keys) if (!before.Rest.ContainsKey(k)) all.Add(k);
            return all;
        }

        protected IEnumerator Hands()
        {
            City_ start = All_();
            yield return Take(_all[2]);
            yield return Take(_plain, KeyCode.LeftShift);
            Check(Only(_all[2], _plain), "two are selected: " + Chosen);
            yield return Shortcut(KeyCode.LeftControl, KeyCode.C);
            yield return Done();
            Check(Mod.Carrying, "Ctrl+C puts a copy under the mouse");
            yield return Point(City.Land(-40f, -110f));
            Same(start, "nothing is made before the click");
            yield return Shoot("1 a copy under the mouse");
            yield return Press(true); yield return Press(false);
            yield return Done();
            City_ one = All_();
            Check(!Mod.Carrying && News(start, one).Count == 2 && Mod.Selection.Count == 2, "a click makes it: " + string.Join(", ", new List<string>(News(start, one)).ToArray()));
            Vector3 middle = (Things.At(Mod.Selection.All[0]) + Things.At(Mod.Selection.All[1])) * 0.5f;
            Check(Mathf.Abs(middle.x + 40f) < 1.5f && Mathf.Abs(middle.z + 110f) < 1.5f, "with its middle under the mouse: " + middle);
            InstanceID prop = Array.Find(Mod.Selection.All, delegate(InstanceID i) { return i.Type == InstanceType.Prop; });
            Check(!prop.IsEmpty && Colors.Store[prop.Prop] == 0x123456, "the copy has the color: " + Colors.Store[prop.Prop]);
            yield return Shoot("2 the copy is made");
            yield return Shortcut(KeyCode.LeftControl, KeyCode.Z);
            yield return Done();
            Same(start, "Ctrl+Z takes the copy away");
            Check(Only(_all[2], _plain), "and selects the first ones: " + Chosen);
            yield return Shortcut(KeyCode.LeftControl, KeyCode.Y);
            yield return Done();
            Same(one, "Ctrl+Y makes the same again");
            yield return Shortcut(KeyCode.LeftControl, KeyCode.Z);
            yield return Done();

            // Several, turned and lifted, with the button in the window.
            UIButton copy = null, delete = null;
            foreach (UIButton b in All<UIButton>(Root)) { if (b.text == Text.Copy) copy = b; if (b.text == Text.Delete) delete = b; }
            yield return Click(copy);
            yield return Done();
            Check(Mod.Carrying, "the button does it too");
            yield return Point(City.Land(-60f, -110f));
            Input.RightDown = true; yield return Frames(2);
            Input.mousePosition += new Vector3(City.Eye.pixelWidth / 1.2f / 8f, 0f);
            yield return Frames(3);
            Input.RightDown = false; yield return Frames(2);
            Check(Mod.Carrying, "turning it does not let it go");
            yield return Shortcut(KeyCode.LeftShift, KeyCode.PageUp);
            for (int i = 0; i < 3; i++)
            {
                yield return Point(City.Land(-60f + 50f * i, -110f));
                Input.Keys = new KeyCode[] { KeyCode.LeftShift };
                yield return Press(true); yield return Press(false);
                Input.Keys = new KeyCode[0];
            }
            yield return Done();
            City_ three = All_();
            Check(Mod.Carrying && News(start, three).Count == 6, "shift makes one after the other: " + News(start, three).Count);
            InstanceID house = Array.Find(Mod.Selection.All, delegate(InstanceID i) { return i.Type == InstanceType.Building; });
            Check(Mathf.Abs(Mathf.DeltaAngle((Things.Angle(house) - Things.Angle(_plain)) * Mathf.Rad2Deg, 45f)) < 0.6f && Mathf.Abs(Things.At(house).y - City.Ground - 1f) < 0.05f, "they are turned and lifted: " + (Things.Angle(house) - Things.Angle(_plain)) * Mathf.Rad2Deg + ", " + Things.At(house).y);
            Input.RightDown = true; yield return Frames(2); Input.RightDown = false; yield return Frames(2);
            Check(!Mod.Carrying && Mod.Mode == Mode.Move && Mod.Selection.Count == 2, "a right click puts it down");
            for (int i = 0; i < 3; i++) Mod.Undo();
            yield return Done();
            Same(start, "three at once are taken back");

            Mod.Selection.Set(new InstanceID[] { _all[2], _plain });
            yield return Shortcut(KeyCode.Delete);
            yield return Done();
            Check(!Things.There(_plain) && !Things.There(_all[2]) && Colors.Store[_all[2].Prop] < 0, "the Delete key deletes");
            Mod.Undo(); yield return Done();
            Mod.Selection.Set(new InstanceID[] { _all[2], _plain });
            yield return Frames(3);
            foreach (UIButton b in All<UIButton>(Root)) if (b.text == Text.Delete) delete = b;
            Mod.Refresh();
            yield return Click(delete);
            yield return Done();
            Check(!Things.There(_plain), "and so does the button");
            Mod.Undo(); yield return Done();
            Same(start, "and it is back");
            yield return PointAway();
            yield return Shoot("3 window");

            // Everything there is, drawn as it will stand.
            List<InstanceID> every = new List<InstanceID>(_all);
            every.Remove(_whole); every.Add(_whole);
            Mod.Selection.Set(every);
            Mod.Copy(); yield return Done();
            yield return Point(City.Land(20f, -40f));
            // The tree in this test has no model.
            Blueprint b2 = Blueprint.ToCopy(every.FindAll(delegate(InstanceID i) { return i.Type != InstanceType.Tree; }));
            RenderManager.CameraInfo view = (RenderManager.CameraInfo)typeof(City).GetField("_view", Hidden).GetValue(City);
            view.m_layerMask = -1;
            string drawing = "";
            try { b2.Draw(view, new Placing { Middle = b2.Middle, Motion = new Motion(20f, 1f, -30f, 0.4f), Follow = true }, UnityEngine.Color.white, false, 1500); }
            catch (Exception e) { drawing = e.ToString(); }
            Check(drawing == "", "the copy can be drawn: " + drawing);
            yield return Shoot("4 everything under the mouse");
            Input.RightDown = true; yield return Frames(2); Input.RightDown = false; yield return Frames(2);

            // Only a node.
            Mod.Selection.Set(new InstanceID[] { Node(NetManager.instance.m_segments.m_buffer[_bent.NetSegment].m_startNode) });
            Mod.Copy(); yield return Done();
            Check(!Mod.Carrying && Mod.Message == Text.CannotCopy, "a node alone gives a message");
            UILabel help = null;
            foreach (UILabel x in All<UILabel>(Root)) if (help == null || Place(x).yMin > Place(help).yMin) help = x;
            string cut = "";
            foreach (string text in new string[] { Text.CopyHelp, Text.NothingCopied, Text.DeleteHelp, Text.Carrying, Text.CannotCopy, string.Format(Text.NotDone, "12345 things") }) if (!Fits(help, text)) cut += " | " + text;
            foreach (UIButton b in All<UIButton>(Root)) if (!Fits(b, b.text)) cut += " | " + b.text;
            Check(cut == "", "there is room for every text" + cut);
        }

        /// <summary>The last copy again, whatever is selected, and after the first one is gone.</summary>
        private IEnumerator Pasting()
        {
            if (Mod.Mode != Mode.Move) Mod.Use(Mode.Move);
            FieldInfo last = typeof(Controller).GetField("_copied", BindingFlags.Instance | BindingFlags.NonPublic);
            last.SetValue(Mod, null);
            Mod.Select(new InstanceID[0]);
            yield return Shortcut(KeyCode.LeftControl, KeyCode.V); yield return Done();
            Check(!Mod.Carrying && Mod.Message == Text.NothingCopied, "there is nothing to paste at first: " + Mod.Message);
            City_ before = All_();
            InstanceID[] some = { _plain, _straight, _all[2] };
            Mod.Select(some);
            yield return Shortcut(KeyCode.LeftControl, KeyCode.C); yield return Done();
            Check(Mod.Carrying, "Ctrl+C takes a copy in the hand");
            Blueprint b = (Blueprint)last.GetValue(Mod);
            Mod.Undo(); yield return Done();
            Check(!Mod.Carrying, "and it can be put away");
            Mod.Select(new InstanceID[0]);
            int steps = 0;
            for (int round = 0; round < 3; round++)
            {
                if (round == 2) { Mod.Select(some); Mod.Delete(); yield return Done(); steps++; Mod.Select(new InstanceID[0]); }
                yield return Shortcut(KeyCode.LeftControl, KeyCode.V); yield return Done();
                Check(Mod.Carrying && last.GetValue(Mod) == b, "Ctrl+V takes the same copy again, " + round);
                yield return Point(City.Land(-40f + 40f * round, -110f));
                yield return Press(true); yield return Press(false);
                yield return Done(); steps++;
                Check(Mod.Message == null && Mod.Selection.Count >= 3 && Mod.Selection.All.Length == new List<InstanceID>(Mod.Selection.All).FindAll(Things.There).Count, "it is placed, " + round + ": " + Mod.Message + " " + Mod.Selection.Count);
                Mod.Select(new InstanceID[0]);
            }
            for (int i = 0; i < 40 && steps > 0 && Colors.Steps.Last != null; i++) { if (Colors.Steps.Last is CityStep) steps--; Mod.Undo(); yield return Done(); }
            Same(before, "and all of it is taken back");
            // Another mod wants the copies to be where the first ones are.
            Others.Add(typeof(Puller.Factory));
            Puller.On = true;
            InstanceID[] small = { _all[2], _all[7] };
            Mod.Select(small);
            Vector3 first = (Things.At(small[0]) + Things.At(small[1])) * 0.5f, apart = Things.At(small[1]) - Things.At(small[0]);
            yield return Shortcut(KeyCode.LeftControl, KeyCode.C); yield return Done();
            Puller.On = false;
            yield return Point(City.Land(-40f, -110f));
            yield return Press(true); yield return Press(false);
            yield return Done();
            InstanceID[] pulled = Mod.Selection.All;
            Check(Puller.Pulls == 2 && pulled.Length == 2, "the other mod has had its say: " + Puller.Pulls + " " + pulled.Length);
            if (pulled.Length == 2)
            {
                Vector3 now = (Things.At(pulled[0]) + Things.At(pulled[1])) * 0.5f;
                Check((now - first).magnitude > 5f && Mathf.Abs(now.x + 40f) < 1f && Mathf.Abs(now.z + 110f) < 1f, "a copy stays where the player has put it: " + now + ", not " + first);
            }
            Mod.Undo(); yield return Done();
            Same(before, "and they are taken back");
            // A click that is over before the next picture, and the keys alone.
            foreach (bool keys in new bool[] { false, true })
            {
                string how = keys ? "Ctrl+V" : "a very quick click";
                Mod.Select(some);
                yield return Shortcut(KeyCode.LeftControl, KeyCode.C); yield return Done();
                yield return Point(City.Land(-40f, -110f));
                if (keys) yield return Shortcut(KeyCode.LeftControl, KeyCode.V);
                else { Input.ClickedAt = Time.frameCount + 1; yield return Frames(3); }
                yield return Done();
                Check(!Mod.Carrying && News(before, All_()).Count >= 3, how + " places the copy: " + News(before, All_()).Count);
                Mod.Undo(); yield return Done();
                Same(before, "and it is taken back after " + how);
            }
        }

        /// <summary>A number that is used by something else in the meantime.</summary>
        protected IEnumerator Junction()
        {
            City_ start = All_();
            Vector3 was = Things.At(_all[2]);
            yield return Step(new InstanceID[] { _all[2] }, new Motion(9f, 0f, 4f, 0f), true);
            Vector3 moved = Things.At(_all[2]);
            Colors.Steps.Add(Painted(_all[2], 0x00FF00));
            Mod.Selection.Set(new InstanceID[] { _all[2] });
            Mod.Delete(); yield return Done();
            // Others take the numbers.
            List<ushort> others = new List<ushort>();
            bool taken = false;
            for (int i = 0; i < 40 && !taken; i++) { ushort k = SelectTest.Prop(_bench, City.Land(150f, -150f)); others.Add(k); taken = k == _all[2].Prop; }
            if (!taken) { ushort k; ColossalFramework.Math.Randomizer d = Numbers.For(PropManager.instance.m_props, _all[2].Prop); PropManager.instance.CreateProp(out k, ref d, _bench, City.Land(150f, -150f), 0f, true); others.Add(k); taken = k == _all[2].Prop; }
            Check(taken, "another prop has the number");
            Mod.Undo(); yield return Done();
            InstanceID now = Mod.Selection.Count == 1 ? Mod.Selection.All[0] : InstanceID.Empty;
            Check(now.Type == InstanceType.Prop && now != _all[2] && Things.At(now) == moved && Colors.Store[now.Prop] == 0x00FF00, "it comes back with another number, in its place and with its color: " + Chosen);
            Mod.Undo(); yield return Done();
            Check(Colors.Store[now.Prop] == 0x123456 && Colors.Store[_all[2].Prop] < 0, "the older change of color finds it: " + Shade.Write(Mathf.Max(0, Colors.Store[now.Prop])));
            Mod.Undo(); yield return Done();
            Check(Things.At(now) == was, "and so does the older move: " + (Things.At(now) - was));
            foreach (ushort k in others) PropManager.instance.ReleaseProp(k);
            yield return Frames(3);
            // Give it its number again for the rest of the test.
            _all[2] = now;
            Check(Portrait().Count == start.Rest.Count, "nothing is left over");
        }

        protected static Step Painted(InstanceID id, int color) { Step s = new Step(Colors.Store, new uint[] { id.Prop }); s.Paint(color); return s; }

        /// <summary>Moves, copies, deletions and colors after each other, and all the way back and forth.</summary>
        protected IEnumerator Together()
        {
            City_ start = All_();
            System.Random dice = new System.Random(11);
            List<City_> looks = new List<City_>();
            Colors.Steps.Clear();
            string wrong = "";
            for (int i = 0; i < 40; i++)
            {
                List<InstanceID> alive = new List<InstanceID>();
                foreach (string k in Portrait().Keys)
                {
                    string[] w = k.Split(' ');
                    uint n = uint.Parse(w[1]);
                    InstanceID id = w[0] == "house" ? House(Things.Whole((ushort)n)) : w[0] == "node" ? Node((ushort)n) : w[0] == "road" ? Road((ushort)n) : w[0] == "prop" ? Prop((ushort)n) : Tree(n);
                    if (w[0] == "house" && (BuildingManager.instance.m_buildings.m_buffer[id.Building].m_flags & Building.Flags.Untouchable) != 0) continue;
                    if (dice.Next(7) == 0 && !alive.Contains(id)) alive.Add(id);
                }
                if (alive.Count == 0) alive.Add(_whole);
                Mod.Selection.Set(alive);
                Motion m = new Motion(dice.Next(-90, 90), dice.Next(3) == 0 ? dice.Next(-3, 9) : 0f, dice.Next(-90, 90), dice.Next(2) == 0 ? (float)dice.NextDouble() * 6f : 0f);
                int what = dice.Next(4);
                if (what == 0) Mod.Delete();
                else if (what == 1)
                {
                    Blueprint b = Blueprint.ToCopy(alive);
                    if (b.Count == 0) { i--; continue; }
                    Mod.Place(b, new Placing { Middle = b.Middle, Motion = m, Follow = true });
                }
                else if (what == 2) { MoveStep s = new MoveStep(Mod.Selection.All); s.Want(m, true); Mod.Moved(s); }
                else
                {
                    InstanceID p = alive.Find(delegate(InstanceID x) { return x.Type == InstanceType.Prop; });
                    if (p.IsEmpty) { i--; continue; }
                    Colors.Steps.Add(Painted(p, dice.Next(0xFFFFFF)));
                }
                yield return Done();
                CityStep c = Colors.Steps.Last as CityStep;
                if (c != null && c.Failed > 0 && wrong == "") wrong = "step " + i + " failed: " + c.Error;
                string lost = Lost();
                if (lost != "" && wrong == "") wrong = "step " + i + ": " + lost;
                looks.Add(All_());
            }
            Check(wrong == "", "40 changes of all kinds: " + wrong);
            for (int i = 39; i >= 0 && wrong == ""; i--)
            {
                string kind = Colors.Steps.Last.What;
                Mod.Undo();
                yield return Done();
                string d = Differ(i == 0 ? start : looks[i - 1], All_());
                if (d != "") wrong = "step " + i + " (" + kind + "): " + d;
            }
            Check(wrong == "", "are taken back one by one, exactly: " + wrong);
            if (wrong != "") yield break;
            List<IStep> list = Colors.Steps.List;
            Mod.GoTo(list[0]);
            for (int i = 0; i < 6; i++) yield return Done();
            Same(looks[39], "a line in the list does all of it again");
            Mod.GoTo(list[39]);
            for (int i = 0; i < 6; i++) yield return Done();
            Same(looks[0], "and goes back again");
            Mod.Undo(); yield return Done();
            Same(start, "and to the beginning");
        }

        /// <summary>With the simulation in a thread of its own, as in the game.</summary>
        protected IEnumerator Threads()
        {
            City_ start = All_();
            Neighbour.Known.Clear(); Neighbour.Wrong.Clear();
            foreach (InstanceID id in _all) Neighbour.Known[id] = "x";
            Neighbour.Two = Neighbour.Whole = true;
            City.StepsAlone = false;
            yield return Frames(2);
            bool stop = false;
            Thread t = new Thread(delegate() { while (!stop) { City.Step(); Thread.Sleep(4); } });
            t.Start();
            for (int i = 0; i < 6; i++)
            {
                Mod.Selection.Set(_all);
                Mod.Delete();
                yield return Until();
                Mod.Undo();
                yield return Until();
                Mod.Copy();
                yield return Until();
                Neighbour.Whole = false;
                yield return Point(City.Land(60f + i, -40f));
                yield return Press(true); yield return Press(false);
                yield return Until();
                Neighbour.Whole = true;
                Mod.Undo();
                Mod.Redo();
                Mod.Undo();
                yield return Until();
            }
            stop = true;
            t.Join();
            City.StepsAlone = true;
            yield return Done();
            Same(start, "with two threads everything is as before");
            Check(Neighbour.Wrong.Count == 0, "the other mod is asked in the thread that draws and answered in the simulation: " + string.Join(", ", Neighbour.Wrong.ToArray()));
            Neighbour.Two = Neighbour.Whole = false;
        }

        protected IEnumerator Until()
        {
            float until = Time.realtimeSinceStartup + 5f;
            do yield return null; while (Mod.Busy && Time.realtimeSinceStartup < until);
            if (Mod.Busy) throw new Exception("The work was never over.");
        }

        // With the real Move It

        /// <summary>What is new, without its numbers, so that two copies can be compared.</summary>
        protected List<string> Copies(City_ before, bool ours)
        {
            City_ now = All_();
            List<string> all = new List<string>();
            NetNode[] nodes = NetManager.instance.m_nodes.m_buffer;
            foreach (string k in News(before, now))
            {
                float[] v = now.Places[k];
                string[] w = k.Split(' ');
                int i = int.Parse(w[1]);
                string what = w[0] == "house" ? BuildingManager.instance.m_buildings.m_buffer[i].Info.name : w[0] == "node" ? nodes[i].Info.name + " with " + nodes[i].CountSegments() : w[0] == "road" ? NetManager.instance.m_segments.m_buffer[i].Info.name : "";
                List<float> values = new List<float>(v);
                if (w[0] == "road")
                {
                    NetSegment s = NetManager.instance.m_segments.m_buffer[i];
                    values.Add(nodes[s.m_startNode].m_position.x); values.Add(nodes[s.m_startNode].m_position.z); values.Add(nodes[s.m_endNode].m_position.x); values.Add(nodes[s.m_endNode].m_position.z);
                }
                else if (w[0] != "node") values.RemoveAt(values.Count - 1);
                // A tree on the land is laid there by the game when the land changes. Move It leaves it in the air until then, and ours never does.
                if ((w[0] == "prop" || w[0] == "tree") && v[v.Length - 1] == 0f) { if (ours && Mathf.Abs(v[1] - City.Height(v[0], v[2])) > 0.1f) what += "in the air"; values[1] = 0f; }
                string text = w[0] + " " + what;
                foreach (float f in values) text += " " + f.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture).Replace("-0.0", "0.0");
                all.Add(text);
            }
            all.Sort(StringComparer.Ordinal);
            return all;
        }

        /// <summary>Numbers can be rounded to either side, so they are compared one by one.</summary>
        protected static string Unlike(List<string> a, List<string> b)
        {
            if (a.Count != b.Count) return a.Count + " and " + b.Count + " things: " + string.Join(" | ", a.ToArray());
            List<string> left = new List<string>(b);
            foreach (string x in a)
            {
                int found = left.FindIndex(delegate(string y) { return Alike(x, y); });
                if (found < 0) return x + " | " + string.Join(" | ", left.FindAll(delegate(string y) { return y.Split(' ')[0] == x.Split(' ')[0]; }).ToArray());
                left.RemoveAt(found);
            }
            return "";
        }

        protected static bool Alike(string x, string y)
        {
            string[] a = x.Split(' '), b = y.Split(' ');
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] == b[i]) continue;
                float p, q;
                if (!float.TryParse(a[i], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out p) || !float.TryParse(b[i], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out q) || Mathf.Abs(p - q) > 0.11f) return false;
            }
            return true;
        }

        protected IEnumerator LikeMoveIt()
        {
            string[] names;
            InstanceID[][] sets = Sets(out names);
            Motion[] moves = { new Motion(23f, 0f, -211f, 0f), new Motion(-60f, 0f, -190f, 0.7f), new Motion(12f, 0f, 260f, 0.3f) };
            List<InstanceID> most = new List<InstanceID>(_all);
            // Move It makes the parts a building has when it is new, and these were put there by the test.
            most.Remove(_whole);
            City_ start = All_();
            Neighbour.Known.Clear();
            for (int i = 0; i < sets.Length; i++)
            {
                if (names[i] == "a building with parts" || names[i] == "a node" || names[i] == "a node inside a building") continue;
                List<InstanceID> set = new List<InstanceID>(names[i] == "everything" ? most.ToArray() : sets[i]);
                set.Remove(_whole);
                for (int j = 0; j < moves.Length; j++)
                    for (int follow = 0; follow < 2; follow++)
                    {
                        Mod.Selection.Set(set);
                        Blueprint b = Blueprint.ToCopy(set);
                        Mod.Place(b, new Placing { Middle = b.Middle, Motion = moves[j], Follow = follow == 1 });
                        yield return Done();
                        List<string> ours = Copies(start, true);
                        string what = names[i] + ", copy " + j + (follow == 1 ? ", over the land" : ", own height");
                        Check(((CityStep)Colors.Steps.Last).Failed == 0, what + " is made: " + ((CityStep)Colors.Steps.Last).Error);
                        Mod.Undo(); yield return Done();
                        Same(start, what + " is taken away");
                        HashSet<Instance> all = new HashSet<Instance>();
                        foreach (InstanceID id in set) all.Add(id);
                        MoveIt.Action.selection = all;
                        DuplicateAction d = new DuplicateAction { moveDelta = new Vector3(moves[j].X, 0f, moves[j].Z), angleDelta = moves[j].Angle, followTerrain = follow == 1 };
                        d.center = b.Middle;
                        ActionQueue.instance.Push(d);
                        ActionQueue.instance.Do();
                        yield return Frames(4);
                        string same = Unlike(ours, Copies(start, false));
                        Check(same == "", what + " is like Move It's: " + same);
                        ActionQueue.instance.Undo();
                        yield return Frames(4);
                        string left = Differ(start, All_());
                        if (left != "") { Note("Move It itself does not take away " + what + ": " + left); start = All_(); }
                        if (City.Errors.Count > 0) yield break;
                    }
            }
            // The same with deleting.
            for (int i = 0; i < 4; i++)
            {
                InstanceID[] set = i == 0 ? sets[1] : i == 1 ? sets[3] : i == 2 ? sets[7] : sets[8];
                start = All_();
                Mod.Selection.Set(set); Mod.Delete(); yield return Done();
                City_ ours = All_();
                Mod.Undo(); yield return Done();
                Same(start, "a deletion is taken back");
                HashSet<Instance> all = new HashSet<Instance>();
                foreach (InstanceID id in set) all.Add(id);
                MoveIt.Action.selection = all;
                ActionQueue.instance.Push(new BulldozeAction());
                ActionQueue.instance.Do();
                yield return Frames(4);
                string same = Differ(ours, All_());
                Check(same == "", "the same is gone as with Move It: " + same);
                ActionQueue.instance.Undo();
                yield return Frames(4);
                string back = Differ(start, All_());
                if (back != "") Note("Move It does not bring back exactly: " + back);
                // Its own things have other numbers now, and the rest of the test needs new ones.
                sets = Sets(out names);
                if (!Array.TrueForAll(sets[3], Things.There) || !Things.There(_straight) || !Things.There(_bent)) break;
            }
        }

        protected IEnumerator Speed()
        {
            yield return PointAway();
            Colors.Steps.Clear();
            List<InstanceID> all = new List<InstanceID>();
            for (int i = 0; i < 5000; i++) all.Add(Prop(SelectTest.Prop(_bench, City.Land(-800f + i % 100 * 8f, -900f + i / 100 * 8f))));
            for (int i = 0; i < 1000; i++) all.Add(House(City.House(_house, City.Land(100f + i % 40 * 16f, -900f + i / 40 * 16f), 0f)));
            City.Finish();
            foreach (InstanceID id in all) Neighbour.Known[id] = "x";
            City_ start = All_();
            Mod.Selection.Set(all);
            System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
            Mod.Delete(); yield return Done();
            double delete = clock.Elapsed.TotalMilliseconds;
            clock.Reset(); clock.Start();
            Mod.Undo(); yield return Done();
            double back = clock.Elapsed.TotalMilliseconds;
            Same(start, "6,000 things come back");
            Mod.Selection.Set(all);
            Mod.Copy(); yield return Done();
            City.Look(new Vector3(-400f, City.Ground, -700f), 900f, 60f, 0f);
            yield return Frames(3);
            RenderManager.CameraInfo view = (RenderManager.CameraInfo)typeof(City).GetField("_view", Hidden).GetValue(City);
            clock.Reset(); clock.Start();
            for (int i = 0; i < 10; i++) City.Tools.CurrentTool.RenderOverlay(view);
            double frames = clock.Elapsed.TotalMilliseconds / 10;
            Mod.Undo();
            Blueprint b = Blueprint.ToCopy(all);
            clock.Reset(); clock.Start();
            Mod.Place(b, new Placing { Middle = b.Middle, Motion = new Motion(0f, 0f, -500f, 0f), Follow = true }); yield return Done();
            double copy = clock.Elapsed.TotalMilliseconds;
            Mod.Undo(); yield return Done();
            Same(start, "6,000 copies are taken away");
            HashSet<Instance> chosen = new HashSet<Instance>();
            foreach (InstanceID id in all) chosen.Add(id);
            MoveIt.Action.selection = chosen;
            clock.Reset(); clock.Start();
            ActionQueue.instance.Push(new BulldozeAction());
            ActionQueue.instance.Do();
            yield return Frames(4);
            double theirs = clock.Elapsed.TotalMilliseconds;
            clock.Reset(); clock.Start();
            ActionQueue.instance.Undo();
            yield return Frames(4);
            Note("6,000 things: deleting takes " + delete.ToString("0") + " ms (Move It " + theirs.ToString("0") + "), bringing them back " + back.ToString("0") + " (Move It " + clock.Elapsed.TotalMilliseconds.ToString("0") + "), copying " + copy.ToString("0") + ". The frames of a copy in the hand take " + frames.ToString("0.0") + " ms.");
        }
    }
}
