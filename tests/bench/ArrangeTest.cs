using System;
using System.Collections;
using System.Collections.Generic;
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
    /// Heights, slopes, lines, turning and mirroring, with the buttons and the mouse, and next to the real Move It. Taking it back has to give
    /// exactly the city from before.
    /// </summary>
    public class ArrangeTest : CopyTest
    {
        private static NetNode[] Nodes { get { return NetManager.instance.m_nodes.m_buffer; } }
        private static NetSegment[] Roads { get { return NetManager.instance.m_segments.m_buffer; } }
        private ushort[] _wave;

        protected override IEnumerator Play()
        {
            Build();
            More();
            _wave = City.Road(_road, City.Land(-240f, -210f), City.Land(-190f, -190f), City.Land(-150f, -225f), City.Land(-90f, -200f), City.Land(-40f, -210f));
            City.Finish();
            CityData data = new CityData();
            data.OnCreated(new SelectTest.CityFile());
            data.OnLoadData();
            yield return StartMod();
            Neighbour.Draws = System.Threading.Thread.CurrentThread.ManagedThreadId;
            Others.Add(typeof(Neighbour.Factory));
            City.Look(new Vector3(115f, City.Ground, -40f), 540f, 55f, 0f);
            Mod.Use(Mode.Move);
            yield return Buttons();
            yield return Ramps();
            yield return Lines();
            yield return Turns();
            yield return Mirrors();
            yield return Random_();
            SelectTest.WakeMoveIt();
            yield return MirrorLikeTheirs();
            yield return LikeTheirs();
            yield return Speed_();
            yield return StopMod();
        }

        private IEnumerator Use(string button, params KeyCode[] keys)
        {
            yield return Point(Button(button));
            Input.Keys = keys;
            yield return Press(true); yield return Press(false);
            Input.Keys = new KeyCode[0];
            yield return Done();
        }

        private IEnumerator Choose(InstanceID id)
        {
            yield return Point(Over(id));
            object tool = typeof(Controller).GetField("_move", Hidden).GetValue(Mod);
            InstanceID hit = (InstanceID)typeof(MoveTool).GetField("_over", Hidden).GetValue(tool);
            if (hit != id) { Note("Under the mouse is " + hit.Type + " " + hit.Index + " and not " + id.Type + " " + id.Index + ", asked: " + Mod.Asks); yield return Shoot("0 missed"); }
            yield return Press(true); yield return Press(false);
            yield return Done();
        }

        /// <summary>What was done is taken back, done again, and taken back.</summary>
        private IEnumerator Around_(City_ start, string what)
        {
            City_ done = All_();
            Mod.Undo(); yield return Done();
            Same(start, what + " is taken back");
            Mod.Redo(); yield return Done();
            Same(done, what + " is done again");
            Mod.Undo(); yield return Done();
            Same(start, what + " is taken back once more");
        }

        private IEnumerator Buttons()
        {
            City_ start = All_();
            InstanceID[] some = { _all[0], _all[1], _all[7], _plain };
            yield return Step(new InstanceID[] { _whole }, new Motion(0f, 7f, 0f, 0f), true);
            yield return Done();
            City_ lifted = All_();
            Mod.Select(some); yield return Frames(2);
            yield return Use(Text.Level);
            Check(Mod.Asks == Text.AskHeight, "the button asks for something to click");
            yield return Point(Over(_whole));
            yield return Shoot("1 what height");
            // A right click stops, and the selection is still there.
            Input.RightDown = true; yield return Frames(2); Input.RightDown = false; yield return Frames(2);
            Check(Mod.Asks == null && Only(some), "a right click stops: " + Chosen);
            Same(lifted, "and nothing has happened");
            // It can be clicked although it cannot be selected.
            Now.Filter.Only(Kind.Props);
            yield return Use(Text.Level);
            yield return Choose(_whole);
            Now.Filter.Only(Kind.Props);
            string wrong = "";
            foreach (InstanceID id in some) if (Mathf.Abs(Things.At(id).y - Things.At(_whole).y) > 0.03f) wrong += " " + id.Type + " " + Things.At(id).y;
            Check(wrong == "" && Only(some) && Colors.Steps.Last.What == "Level 4 things", "all have the height of the house:" + wrong + ", " + Colors.Steps.Last.What);
            Check(PropManager.instance.m_props.m_buffer[_all[0].Prop].FixedHeight && TreeManager.instance.m_trees.m_buffer[_all[7].Tree].FixedHeight, "and keep it");
            yield return Use(Text.Level);
            yield return Choose(_whole);
            Check(Mod.Message == Text.NoLevel && Colors.Steps.Last.What == "Level 4 things", "once more changes nothing: " + Mod.Message);
            // Down again.
            City_ level = All_();
            yield return Use(Text.Ground);
            foreach (InstanceID id in some) if (Mathf.Abs(Things.At(id).y - City.Ground) > 0.03f) wrong += " " + id.Type + " " + Things.At(id).y;
            Check(wrong == "" && !PropManager.instance.m_props.m_buffer[_all[0].Prop].FixedHeight && !PropManager.instance.m_props.m_buffer[_all[1].Prop].FixedHeight && (BuildingManager.instance.m_buildings.m_buffer[_plain.Building].m_flags & Building.Flags.FixedHeight) == 0, "down on the land, and they follow it again:" + wrong);
            yield return Around_(level, "putting things on the land");
            Mod.Undo(); yield return Done();
            Same(lifted, "the heights are taken back");
            Mod.Undo(); yield return Done();
            Mod.Undo(); yield return Done();
            Same(start, "all of it is taken back");
            Mod.Select(some); yield return Frames(2);
            yield return PointAway();
            yield return Shoot("2 the window");
            yield return Use(Text.Level);
            yield return Shortcut(KeyCode.LeftControl, KeyCode.Z);
            Check(Mod.Asks == null && Only(some), "Ctrl+Z stops it, and takes nothing back");
            Mod.Selection.Set(new InstanceID[0]); Mod.Refresh();
        }

        private static float Y(ushort node) { return Nodes[node].m_position.y; }

        private IEnumerator Ramps()
        {
            City_ start = All_();
            // Two sides of a square, and back again: 60 out, 20 across, 60 back.
            Vector3 o = City.Land(170f, -120f);
            ushort[] ramp = City.Road(_bridge, o, o + new Vector3(30f, 0f, 0f), o + new Vector3(60f, 0f, 0f), o + new Vector3(60f, 0f, 20f), o + new Vector3(30f, 0f, 20f), o + new Vector3(0f, 20f, 20f));
            City.Finish();
            List<ushort> nodes = new List<ushort> { Roads[ramp[0]].m_startNode };
            foreach (ushort r in ramp) nodes.Add(Roads[r].m_endNode);
            City_ flat = All_();
            Mod.Selection.Set(Array.ConvertAll(nodes.ToArray(), delegate(ushort k) { return Node(k); }));
            Mod.Slope(false); yield return Done();
            string heights = "";
            float[] wanted = { 0f, 30f, 60f, 80f, 110f, 140f };
            bool even = true;
            for (int i = 0; i < 6; i++) { float up = Y(nodes[i]) - Y(nodes[0]); heights += " " + up.ToString("0.00"); if (Mathf.Abs(up - 20f * wanted[i] / 140f) > 0.05f) even = false; }
            Check(even, "a ramp that bends rises evenly all the way:" + heights);
            yield return Shoot("3 a ramp");
            yield return Around_(flat, "a slope");
            // Only the roads are selected.
            Mod.Selection.Set(Array.ConvertAll(ramp, delegate(ushort r) { return Road(r); }));
            Mod.Slope(false); yield return Done();
            Check(Mathf.Abs(Y(nodes[3]) - Y(nodes[0]) - 20f * 80f / 140f) < 0.05f, "the roads alone are enough: " + (Y(nodes[3]) - Y(nodes[0])));
            yield return Around_(flat, "a slope of roads");
            // One node.
            Mod.Selection.Set(new InstanceID[] { Node(nodes[4]) });
            Mod.Slope(false); yield return Done();
            Check(Mathf.Abs(Y(nodes[4]) - Y(nodes[0]) - 10f) < 0.05f, "one node comes between its neighbours: " + (Y(nodes[4]) - Y(nodes[0])));
            yield return Around_(flat, "a slope of one node");
            // Two clicks, with Shift on the button.
            Mod.Select(new InstanceID[] { _all[2], _all[3] }); yield return Frames(2);
            yield return Step(new InstanceID[] { _plain }, new Motion(0f, 12f, 0f, 0f), true);
            yield return Done();
            City_ before = All_();
            Mod.Selection.Set(new InstanceID[] { _all[2], _all[3] }); Mod.Refresh();
            yield return Use(Text.Slope, KeyCode.LeftShift);
            Check(Mod.Asks == Text.AskFirst, "with Shift it asks for the ends: " + Mod.Asks);
            yield return Choose(_plain);
            Check(Mod.Asks == Text.AskSecond, "and for the other one: " + Mod.Asks);
            yield return Choose(_all[5]);
            Vector3 a = Things.At(_plain), b = Things.At(_all[5]), p = Things.At(_all[2]);
            float t = ((p.x - a.x) * (b.x - a.x) + (p.z - a.z) * (b.z - a.z)) / ((b.x - a.x) * (b.x - a.x) + (b.z - a.z) * (b.z - a.z));
            Check(Mathf.Abs(p.y - a.y - (b.y - a.y) * t) < 0.03f && t > 0.1f && t < 0.9f, "it lies on the slope between them: " + p.y + " at " + t);
            yield return Around_(before, "a slope between two places");
            Mod.Undo(); yield return Done();
            foreach (ushort r in ramp) NetManager.instance.ReleaseSegment(r, false);
            Colors.Steps.Clear();
            City.Finish();
            Same(start, "the ramp is gone");
        }

        private IEnumerator Lines()
        {
            City_ start = All_();
            List<ushort> nodes = new List<ushort> { Roads[_wave[0]].m_startNode };
            foreach (ushort r in _wave) nodes.Add(Roads[r].m_endNode);
            // With and without the roads in the selection. In Move It the roads keep their bends if they are selected.
            for (int with = 0; with < 3; with++)
            {
                List<InstanceID> all = with == 2 ? new List<InstanceID>() : nodes.ConvertAll<InstanceID>(Node);
                if (with > 0) foreach (ushort r in _wave) all.Add(Road(r));
                Mod.Selection.Set(all); Mod.Refresh();
                yield return Use(Text.Line);
                string wrong = "";
                Vector3 a = Nodes[nodes[0]].m_position, b = Nodes[nodes[4]].m_position, way = (b - a).normalized;
                for (int i = 1; i < 4; i++) if ((Nodes[nodes[i]].m_position - Vector3.Lerp(a, b, i / 4f)).magnitude > 0.02f) wrong += " node " + i + (Nodes[nodes[i]].m_position - a);
                foreach (ushort r in _wave) if (Vector3.Dot(Roads[r].m_startDirection, way) < 0.9999f || Vector3.Dot(Roads[r].m_endDirection, way) > -0.9999f) wrong += " road " + Roads[r].m_startDirection + Roads[r].m_endDirection;
                Check(wrong == "" && Colors.Steps.Last.What.StartsWith("Line up"), "a road becomes straight" + wrong);
                if (with == 0) yield return Shoot("4 a straight road");
                yield return Around_(start, "a line");
            }
            Mod.Selection.Set(new InstanceID[] { _all[0], _all[1] });
            Mod.Line(true); yield return Done();
            Check(Mod.Message == Text.NoLine, "two things are in a line already: " + Mod.Message);
        }

        private static float Apart(float a, float b) { return Mathf.Abs(Mathf.DeltaAngle(a * Mathf.Rad2Deg, b * Mathf.Rad2Deg)); }

        private IEnumerator Turns()
        {
            City_ start = All_();
            InstanceID[] some = { _all[0], _all[2], _plain, _all[7], _whole };
            Mod.Selection.Set(some); Mod.Refresh();
            Vector3 part = Quaternion.Inverse(Quaternion.AngleAxis(Things.Angle(_whole) * Mathf.Rad2Deg, Vector3.down)) * (Things.At(_part) - Things.At(_whole));
            yield return Use(Text.Each);
            yield return Choose(_stop);
            Check(Mod.Message == null, "a station shows the way");
            string wrong = "";
            foreach (InstanceID id in new InstanceID[] { _all[0], _all[2], _plain, _whole }) if (Apart(Things.Angle(id), Things.Angle(_stop)) > 0.02f) wrong += " " + id.Type + " " + Things.Angle(id);
            Check(wrong == "" || Mod.Message == Text.NoTurn, "each is turned like the station:" + wrong);
            if (Colors.Steps.Last != null && Colors.Steps.Last.What.StartsWith("Turn")) yield return Around_(start, "turning each");
            // The road goes to the east, and the houses keep the side their front is on.
            Mod.Selection.Set(some); Mod.Refresh();
            float angle = Things.Angle(_plain);
            yield return Use(Text.Each);
            yield return Choose(_bent);
            float road = MoveTool.LineOf(_bent.NetSegment).Angle;
            Check(Mathf.Min(Apart(Things.Angle(_plain), road), Apart(Things.Angle(_plain), road + Mathf.PI)) < 0.05f && Apart(Things.Angle(_plain), angle) < 90f, "a road shows a way too: " + Things.Angle(_plain) * Mathf.Rad2Deg);
            Vector3 now = Quaternion.Inverse(Quaternion.AngleAxis(Things.Angle(_whole) * Mathf.Rad2Deg, Vector3.down)) * (Things.At(_part) - Things.At(_whole));
            Check((now - part).magnitude < 0.02f, "the parts of a building go around with it: " + (now - part));
            Check(Lost() == "", "the game can find every building: " + Lost());
            yield return Around_(start, "turning by a road");
            // As one.
            Mod.Selection.Set(new InstanceID[] { _plain, _all[0], _all[1], _all[7] }); Mod.Refresh();
            float far = (Things.At(_plain) - Things.At(_all[7])).magnitude;
            yield return Use(Text.Together);
            yield return Choose(_bent);
            Check(Mathf.Abs((Things.At(_plain) - Things.At(_all[7])).magnitude - far) < 0.4f && Colors.Steps.Last.What == "Turn 4 things", "all are turned as one, and keep their distances");
            yield return Around_(start, "turning all");
            // A road by itself is turned the way of another.
            Mod.Selection.Set(new InstanceID[] { _straight }); Mod.Refresh();
            yield return Use(Text.Together);
            yield return Choose(_bent);
            Vector3 line = Nodes[Roads[_straight.NetSegment].m_endNode].m_position - Nodes[Roads[_straight.NetSegment].m_startNode].m_position;
            Check(Mathf.Min(Apart(Mathf.Atan2(line.z, line.x), road), Apart(Mathf.Atan2(line.z, line.x), road + Mathf.PI)) < 0.05f, "a road is turned the way of another: " + line);
            yield return Around_(start, "turning a road");
            Mod.Selection.Set(some); Mod.Refresh();
            yield return Use(Text.Chance);
            Check(Apart(Things.Angle(_all[0]), Things.Angle(_all[2])) > 0.01f, "by chance they are not alike");
            yield return Around_(start, "turning by chance");
        }

        private static float Side(Mirror m, Vector3 at) { float x = at.x, z = at.z; m.Take(ref x, ref z); return new Vector2(x - at.x, z - at.z).magnitude; }

        private IEnumerator Mirrors()
        {
            City_ start = All_();
            Neighbour.Known.Clear(); Neighbour.Wrong.Clear(); Neighbour.Mirrored.Clear();
            foreach (InstanceID id in new InstanceID[] { _plain, _bent, _all[2] }) Neighbour.Known[id] = "x";
            InstanceID[] some = { _all[2], _all[3], _plain, _bent, _all[7] };
            Mod.Selection.Set(some); Mod.Refresh();
            Mirror m = MoveTool.LineOf(_straight.NetSegment);
            yield return Use(Text.Mirror);
            Check(Mod.Asks == Text.AskMirror, "the button asks for a road");
            yield return Point(Over(_straight));
            Same(start, "nothing is made before the click");
            yield return Shoot("5 how it will look");
            yield return Choose(_straight);
            City_ one = All_();
            // Two props, a house, a tree, and a road with its two nodes.
            Check(News(start, one).Count == 7 && Mod.Selection.Count == 7 && Colors.Steps.Last.What.StartsWith("Mirror"), "a mirrored copy is made: " + News(start, one).Count + ", " + Colors.Steps.Last.What);
            string wrong = "";
            foreach (InstanceID id in Mod.Selection.All)
            {
                Vector3 at = Things.At(id);
                float x = at.x, z = at.z;
                m.Take(ref x, ref z);
                InstanceID first = Array.Find(some, delegate(InstanceID i) { Vector3 d = Things.At(i) - at; return i.Type == id.Type && new Vector2(Things.At(i).x - x, Things.At(i).z - z).magnitude < 0.05f; });
                if (id.Type == InstanceType.NetNode) continue;
                if (first.IsEmpty) { wrong += " " + id.Type + at; continue; }
                if ((id.Type == InstanceType.Prop || id.Type == InstanceType.Building) && Apart(Things.Angle(id), m.Turned(Things.Angle(first))) > 0.02f) wrong += " " + id.Type + " turned " + Things.Angle(id);
            }
            Check(wrong == "", "each lies where the mirror shows it:" + wrong);
            Check(Neighbour.Mirrored.Count == 3 && Neighbour.Wrong.Count == 0, "the other mod is told that it is a mirror: " + Neighbour.Mirrored.Count + string.Join(", ", Neighbour.Wrong.ToArray()));
            yield return Shoot("6 mirrored");
            yield return Around_(start, "a mirrored copy");
            // The road that ends in the line stays one with its copy, and the line itself is not made again.
            ushort side = 0;
            for (int i = 1; i < Roads.Length; i++) if (Roads[i].m_flags != 0 && Mathf.Abs(Nodes[Roads[i].m_startNode].m_position.x + 80f) < 0.1f && Mathf.Abs(Nodes[Roads[i].m_startNode].m_position.z) < 0.1f && Mathf.Abs(Nodes[Roads[i].m_endNode].m_position.z + 80f) < 0.1f) side = (ushort)i;
            ushort cross = Roads[side].m_startNode;
            int had = Nodes[cross].CountSegments();
            Mod.Selection.Set(new InstanceID[] { Road(side), _straight }); Mod.Refresh();
            yield return Use(Text.Mirror);
            yield return Choose(_straight);
            City_ joined = All_();
            Check(side != 0 && News(start, joined).Count == 2 && Nodes[cross].CountSegments() == had + 1, "a road out from the line becomes a crossing: " + News(start, joined).Count + " new, " + Nodes[cross].CountSegments() + " roads");
            yield return Around_(start, "a mirrored crossing");
            // A station is turned, and its own roads with it.
            Mod.Selection.Set(new InstanceID[] { _stop }); Mod.Refresh();
            yield return Use(Text.Mirror);
            yield return Choose(_straight);
            InstanceID copy = Array.Find(Mod.Selection.All, delegate(InstanceID i) { return i.Type == InstanceType.Building; });
            Check(copy != _stop && !copy.IsEmpty, "a station is mirrored");
            if (!copy.IsEmpty)
            {
                List<string> a = Inside_(_stop), b = Inside_(copy);
                Check(string.Join(" ", a.ToArray()) == string.Join(" ", b.ToArray()), "its own roads lie in it as before: " + string.Join(" ", a.ToArray()) + " | " + string.Join(" ", b.ToArray()));
            }
            yield return Around_(start, "a mirrored station");
            // Zones on one side.
            NetSegment.Flags2 was = Roads[_zoned.NetSegment].m_flags2;
            Roads[_zoned.NetSegment].m_flags2 = was & ~NetSegment.Flags2.ZoneBoth | NetSegment.Flags2.ZoneLeft;
            Mod.Selection.Set(new InstanceID[] { _zoned });
            Mod.Mirror(); yield return Done();
            yield return Choose(_straight);
            InstanceID z2 = Array.Find(Mod.Selection.All, delegate(InstanceID i) { return i.Type == InstanceType.NetSegment; });
            Check(z2 != _zoned && Roads[z2.NetSegment].m_blockStartLeft == 0 && Roads[z2.NetSegment].m_blockStartRight != 0, "squares on the left come to the right: " + Roads[z2.NetSegment].m_flags2);
            Mod.Undo(); yield return Done();
            Roads[_zoned.NetSegment].m_flags2 = was;
            Same(start, "taken back");
        }

        /// <summary>Where the nodes of a building lie, seen from the building.</summary>
        private static List<string> Inside_(InstanceID house)
        {
            List<string> all = new List<string>();
            for (ushort k = BuildingManager.instance.m_buildings.m_buffer[house.Building].m_netNode; k != 0; k = Nodes[k].m_nextBuildingNode)
            {
                Vector3 p = Quaternion.Inverse(Quaternion.AngleAxis(Things.Angle(house) * Mathf.Rad2Deg, Vector3.down)) * (Nodes[k].m_position - Things.At(house));
                all.Add(Mathf.RoundToInt(p.x) + "," + Mathf.RoundToInt(p.z));
            }
            all.Sort();
            return all;
        }

        /// <summary>All of it in a mixture, and all the way back and forth.</summary>
        /// <summary>The free numbers of one of the game's lists. Each has to be there once, and none that is in use.</summary>
        private static string Free<T>(Array16<T> list, Func<int, bool> used) where T : struct
        {
            ushort[] free = (ushort[])typeof(Array16<T>).GetField("m_unusedItems", Hidden).GetValue(list);
            uint count = (uint)typeof(Array16<T>).GetField("m_unusedCount", Hidden).GetValue(list);
            HashSet<ushort> seen = new HashSet<ushort>();
            for (int i = 0; i < count; i++)
            {
                if (!seen.Add(free[i])) return typeof(T).Name + " " + free[i] + " is free twice";
                if (used(free[i])) return typeof(T).Name + " " + free[i] + " is free and in use";
            }
            // The game never gives out number 0.
            for (int i = 1; i < list.m_size; i++) if (!used(i) && !seen.Contains((ushort)i)) return typeof(T).Name + " " + i + " is lost";
            return "";
        }

        private static string FreeNumbers()
        {
            NetManager n = NetManager.instance;
            Building[] b = BuildingManager.instance.m_buildings.m_buffer;
            string wrong = Free(n.m_segments, delegate(int i) { return n.m_segments.m_buffer[i].m_flags != 0; });
            if (wrong == "") wrong = Free(n.m_nodes, delegate(int i) { return n.m_nodes.m_buffer[i].m_flags != 0; });
            return wrong != "" ? wrong : Free(BuildingManager.instance.m_buildings, delegate(int i) { return b[i].m_flags != 0; });
        }

        /// <summary>An old number is asked for, wherever it lies among the free ones.</summary>
        private void Asked()
        {
            Array16<NetSegment> list = NetManager.instance.m_segments;
            ushort[] free = (ushort[])typeof(Array16<NetSegment>).GetField("m_unusedItems", Hidden).GetValue(list);
            int count = (int)(uint)typeof(Array16<NetSegment>).GetField("m_unusedCount", Hidden).GetValue(list);
            const ushort number = 20000;
            Randomizer dice = new Randomizer((uint)number);
            int drawn = dice.Int32((uint)count);
            foreach (int place in new int[] { drawn, count - 1, 5 })
            {
                int now = Array.IndexOf(free, number, 0, count);
                ushort there = free[place];
                free[place] = number; free[now] = there;
                Randomizer with = Numbers.For(list, number);
                ushort got;
                list.CreateItem(out got, ref with);
                list.ReleaseItem(got);
                string wrong = FreeNumbers();
                Check(got == number && wrong == "", "an old number is given again from place " + place + " of " + count + ": " + got + " " + wrong);
            }
        }

        private IEnumerator Random_()
        {
            Colors.Steps.Clear();
            City_ start = All_();
            Check(FreeNumbers() == "", "the free numbers are in order from the start: " + FreeNumbers());
            Asked();
            System.Random dice = new System.Random(3);
            List<City_> looks = new List<City_>();
            string wrong = "", kinds = "";
            for (int i = 0; i < 40 && wrong == ""; i++)
            {
                List<InstanceID> some = _all.FindAll(delegate { return dice.Next(4) == 0; });
                if (some.Count == 0) some.Add(_whole);
                Mod.Selection.Set(some);
                IStep last = Colors.Steps.Last;
                float angle = (float)dice.NextDouble() * 6f, y = City.Ground + dice.Next(-3, 12);
                int what = dice.Next(8);
                if (what == 0) Do("Level", new Plan { Did = "Level {0}", Ends = true, Make = delegate(List<Placed> all) { Arrange.Level(all, y); } });
                else if (what == 1) Mod.Ground();
                else if (what == 2) Mod.Slope(false);
                else if (what == 3) Mod.Line(dice.Next(2) == 0);
                else if (what == 4) Do("Each", new Plan { Did = "Turn {0}", Make = delegate(List<Placed> all) { Arrange.Face(all, angle, true); } });
                else if (what == 5) Mod.Chance();
                else if (what == 6) { MoveStep s = new MoveStep(Mod.Selection.All); s.Want(new Motion(dice.Next(-60, 60), 0f, dice.Next(-60, 60), angle), true); Mod.Moved(s); }
                // The station would cut the roads it comes to lie on.
                else { some.Remove(_stop); if (some.Count == 0) some.Add(_plain); Mod.Selection.Set(some); Blueprint b = Blueprint.ToCopy(some); if (b.Count == 0) { i--; continue; } Mod.Place(b, new Placing { Mirror = new Mirror(dice.Next(-200, 200), dice.Next(-200, 200), dice.Next(-200, 200), 0.5f), Follow = dice.Next(2) == 0 }); }
                yield return Done();
                if (Colors.Steps.Last == last) { i--; continue; }
                kinds += Colors.Steps.Last.What[0];
                MoveStep m = Colors.Steps.Last as MoveStep;
                CityStep c = Colors.Steps.Last as CityStep;
                if (m != null && m.Failed > 0) wrong = "step " + i + " failed (" + Colors.Steps.Last.What + ")";
                if (c != null && c.Failed > 0) wrong = "step " + i + " failed: " + c.Error;
                string lost = Lost();
                if (lost != "") wrong = "step " + i + ": " + lost;
                looks.Add(All_());
            }
            Check(wrong == "", "40 changes of all kinds: " + wrong);
            for (int i = looks.Count - 1; i >= 0 && wrong == ""; i--)
            {
                string kind = Colors.Steps.Last.What;
                Mod.Undo(); yield return Done();
                string d = Differ(i == 0 ? start : looks[i - 1], All_());
                if (d != "") wrong = "step " + i + " (" + kind + "): " + d;
            }
            Check(wrong == "", "are taken back one by one, exactly: " + wrong);
            Note("The changes were " + kinds + ".");
            if (wrong != "") yield break;
            Mod.GoTo(Colors.Steps.List[0]);
            for (int i = 0; i < 6; i++) yield return Done();
            string again = Differ(Unnamed(looks[looks.Count - 1]), Unnamed(All_()));
            Check(again == "", "all of them are done again: " + again);
            Check(FreeNumbers() == "", "the game still has every number once: " + FreeNumbers());
            for (int i = 0; i < looks.Count; i++) Mod.Undo();
            for (int i = 0; i < 6; i++) yield return Done();
            Same(start, "and taken back at once");
        }

        private static City_ Unnamed(City_ c)
        {
            foreach (string k in new List<string>(c.Rest.Keys)) c.Rest[k] = System.Text.RegularExpressions.Regex.Replace(c.Rest[k], "seed [0-9]+", "");
            return c;
        }

        /// <summary>A plan as the buttons make it, without the click.</summary>
        private void Do(string name, Plan p) { typeof(Controller).GetMethod("Arrange", Hidden).Invoke(Mod, new object[] { p }); }

        // With the real Move It

        private static MoveIt.Action Their(string name, InstanceID[] ids, params object[] fields)
        {
            HashSet<Instance> all = new HashSet<Instance>();
            foreach (InstanceID id in ids) all.Add(id);
            MoveIt.Action.selection = all;
            Type t = typeof(MoveItTool).Assembly.GetType("MoveIt." + name);
            object a = Activator.CreateInstance(t, true);
            for (int i = 0; i < fields.Length; i += 2)
            {
                FieldInfo f = t.GetField((string)fields[i]);
                if (f != null) f.SetValue(a, f.FieldType.IsEnum ? Enum.Parse(f.FieldType, (string)fields[i + 1]) : fields[i + 1]);
                else t.GetProperty((string)fields[i]).SetValue(a, fields[i + 1], null);
            }
            return (MoveIt.Action)a;
        }

        private static Instance Of(InstanceID id) { Instance i = id; return i; }

        private IEnumerator LikeTheirs()
        {
            // Move It only keeps the height of a part that has the mark.
            BuildingManager.instance.m_buildings.m_buffer[_part.Building].m_flags |= Building.Flags.FixedHeight;
            List<InstanceID> nodes = new List<InstanceID>();
            nodes.Add(Node(Roads[_wave[0]].m_startNode));
            foreach (ushort r in _wave) nodes.Add(Node(Roads[r].m_endNode));
            List<InstanceID> mixed = new List<InstanceID> { _all[0], _all[3], _all[7], _plain, _whole, nodes[1], nodes[2], _stop };
            InstanceID[][] sets = { _all.GetRange(0, 6).ToArray(), _all.GetRange(6, 4).ToArray(), new InstanceID[] { _plain, _whole, _all[2] }, nodes.ToArray(), mixed.ToArray() };
            string[] names = { "props", "trees", "houses and a prop", "nodes", "a mixture" };
            // Something to straighten: out of the line, and in different heights.
            System.Random dice = new System.Random(5);
            for (int i = 0; i < 10; i++) { yield return Step(new InstanceID[] { _all[i] }, new Motion(dice.Next(-8, 8), dice.Next(1, 6), dice.Next(-9, 9), i), true); }
            yield return Step(new InstanceID[] { _plain }, new Motion(4f, 9f, 0f, 0f), true);
            foreach (InstanceID n in nodes) yield return Step(new InstanceID[] { n }, new Motion(0f, dice.Next(0, 9), 0f, 0f), true);
            yield return Done();
            string[] kinds = { "height", "land", "slope", "slope between two", "line", "line with its distances", "turn each" };
            for (int i = 0; i < sets.Length; i++)
                for (int k = 0; k < kinds.Length; k++)
                    for (int follow = 0; follow < (k == 4 || k == 5 ? 2 : 1); follow++)
                    {
                        Dictionary<string, float[]> start = Look();
                        InstanceID[] set = sets[i];
                        Vector3 a = Things.At(_plain), b = Things.At(_all[8]);
                        bool f = follow == 1;
                        Plan p = new Plan { Did = "{0}", Cannot = "-" };
                        MoveIt.Action t = null;
                        if (k == 0) { p.Make = delegate(List<Placed> all) { Arrange.Level(all, 71f); }; t = Their("AlignHeightAction", set, "height", 71f); }
                        if (k == 1) { p.Make = Arrange.Ground; p.Surface = true; t = Their("AlignTerrainHeightAction", set); }
                        if (k == 2) { p.Make = delegate(List<Placed> all) { foreach (Placed one in all) one.Roads = null; Arrange.Slope(all); }; t = Their("AlignSlopeAction", set, "mode", "Auto"); }
                        if (k == 3) { p.Make = delegate(List<Placed> all) { Arrange.Slope(all, a.x, a.y, a.z, b.x, b.y, b.z); }; t = Their("AlignSlopeAction", set, "PointA", Of(_plain), "PointB", Of(_all[8])); }
                        if (k == 4 || k == 5) { bool even = k == 4; p.Make = delegate(List<Placed> all) { Arrange.Line(all, even, f); if (!even) Crooked(all, f, set); }; t = Their("LineAction", set, "mode", even ? "Spaced" : "Unspaced", "followTerrain", f); }
                        if (k == 6) { p.Make = delegate(List<Placed> all) { Arrange.Face(all, 0.8f, false); }; t = Their("AlignIndividualAction", set, "newAngle", 0.8f, "followTerrain", true); }
                        string what = kinds[k] + " of " + names[i] + (f ? ", over the land" : "");
                        Mod.Selection.Set(set);
                        Now.FollowLand = f || k == 6;
                        IStep last = Colors.Steps.Last;
                        Do("", p);
                        yield return Done();
                        MoveStep s = Colors.Steps.Last as MoveStep;
                        bool did = Colors.Steps.Last != last;
                        Check(!did || s.Failed == 0, what + " fails nowhere: " + (did ? s.TakeError() : ""));
                        Dictionary<string, float[]> ours = Look();
                        if (did) { Mod.Undo(); yield return Done(); }
                        string back = Differ(start, Look(), 0f, true);
                        Check(back == "", what + " is taken back exactly: " + back);
                        string failed = "";
                        try { t.Do(); } catch (Exception e) { failed = e.Message; }
                        yield return Frames(3);
                        string same = failed == "" ? Differ(Rounded(ours), Rounded(Look()), 0.06f, false) : "Move It fails: " + failed;
                        if (failed != "") Note(what + ": " + same); else Check(same == "", what + " is like Move It's: " + same);
                        t.Undo();
                        yield return Frames(3);
                        Restore(start);
                        yield return Frames(2);
                        string left = Differ(start, Look(), 0.05f, false);
                        if (left != "") { Note("Move It itself does not take back " + what + ": " + left); }
                        if (City.Errors.Count > 0) yield break;
                    }
            Now.FollowLand = true;
        }

        /// <summary>Move It lays trees on the land again, unless there is another mod that lifts them. So their heights are left out.</summary>
        private static Dictionary<string, float[]> Rounded(Dictionary<string, float[]> all)
        {
            foreach (KeyValuePair<string, float[]> one in all) if (one.Key.StartsWith("tree")) for (int i = 0; i < one.Value.Length; i++) if (i != 0 && i != 2) one.Value[i] = 0f;
            return all;
        }

        /// <summary>
        /// When things keep their distances, Move It takes the difference in height as a part of how far along the line they are. Ours goes straight
        /// in to the line. Here that is added, so that all the rest can be compared.
        /// </summary>
        private static void Crooked(List<Placed> all, bool follow, InstanceID[] set)
        {
            Placed a, b;
            Arrange.Farthest(all, out a, out b);
            // It also makes a difference which of the ends was selected first.
            if (Array.FindIndex(set, delegate(InstanceID i) { return i.RawData == a.Id; }) > Array.FindIndex(set, delegate(InstanceID i) { return i.RawData == b.Id; })) { Placed c = a; a = b; b = c; }
            Vector3 line = new Vector3(b.X - a.X, b.Y - a.Y, b.Z - a.Z);
            float far = new Vector2(line.x, line.z).magnitude;
            foreach (Placed p in all)
            {
                Vector3 d = new Vector3(p.X - a.X, p.Y - a.Y, p.Z - a.Z);
                float flat = new Vector2(d.x, d.z).magnitude;
                if (p == a || p == b || flat < 0.01f) continue;
                float t = (d.x * line.x + d.z * line.z) / (far * far), more = t * d.magnitude / flat * far / line.magnitude - t;
                p.By = new Motion(p.By.X + line.x * more, follow ? 0f : p.By.Y + line.y * more, p.By.Z + line.z * more, 0f);
            }
        }

        private IEnumerator MirrorLikeTheirs()
        {
            string[] names;
            InstanceID[][] sets = Sets(out names);
            City_ start = All_();
            Neighbour.Known.Clear();
            Vector3[] lines = { City.Land(0f, 0f), City.Land(80f, 0f), City.Land(100f, 60f), City.Land(160f, 120f) };
            for (int i = 0; i < sets.Length; i++)
            {
                // Move It makes the copy of a station on top of the first one, and that cuts its roads. Undo does not mend them.
                if (names[i] == "a station" || names[i] == "a building with parts" || names[i] == "a node" || names[i] == "a node inside a building" || names[i] == "everything") continue;
                List<InstanceID> set = new List<InstanceID>(sets[i]);
                set.Remove(_whole);
                for (int j = 0; j < 2; j++)
                {
                    Vector3 a = lines[j * 2], b = lines[j * 2 + 1];
                    string what = names[i] + " in mirror " + j;
                    Mod.Selection.Set(set);
                    // Joining is not what this is about.
                    Now.Join = false;
                    Mod.Place(Blueprint.ToCopy(set), new Placing { Mirror = new Mirror(a.x, a.z, b.x, b.z), Follow = true });
                    yield return Done();
                    Now.Join = true;
                    List<string> ours = Copies(start, true);
                    Mod.Undo(); yield return Done();
                    Same(start, what + " is taken away");
                    MoveIt.Action t = Their("AlignMirrorAction", set.ToArray(), "mirrorPivot", (a + b) / 2f, "mirrorAngle", -Mathf.Atan2(b.x - a.x, b.z - a.z), "followTerrain", true);
                    ActionQueue.instance.Push(t);
                    ActionQueue.instance.Do();
                    yield return Frames(3);
                    // The last line of it asks for the Shift key in a way that only works in the game. All of the work is done by then.
                    try { t.GetType().GetMethod("DoMirrorProcess").Invoke(t, null); } catch (TargetInvocationException e) { if (!(e.InnerException is NullReferenceException)) throw; }
                    yield return Frames(4);
                    string same = Unlike(ours, Copies(start, false));
                    Check(same == "" && ours.Count > 0, what + " is like Move It's: " + same);
                    ActionQueue.instance.Undo();
                    yield return Frames(4);
                    string left = Differ(start, All_());
                    if (left != "") { Note("Move It itself does not take away " + what + ": " + left); start = All_(); }
                    if (City.Errors.Count > 0) yield break;
                }
            }
        }

        private IEnumerator Speed_()
        {
            yield return PointAway();
            Colors.Steps.Clear();
            List<InstanceID> all = new List<InstanceID>();
            for (int i = 0; i < 5000; i++) all.Add(Prop(SelectTest.Prop(_bench, City.Land(-800f + i % 100 * 8f, -900f + i / 100 * 8f))));
            City.Finish();
            Dictionary<string, float[]> start = Look();
            Mod.Selection.Set(all);
            Now.FollowLand = false;
            System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
            Mod.Line(true); yield return Done();
            double ours = clock.Elapsed.TotalMilliseconds;
            Mod.Undo(); yield return Done();
            Check(Differ(start, Look(), 0f, true) == "", "5,000 props come back from a line: " + Differ(start, Look(), 0f, true));
            clock.Reset(); clock.Start();
            MoveIt.Action t = Their("LineAction", all.ToArray(), "mode", "Spaced", "followTerrain", false);
            t.Do();
            yield return Frames(4);
            Note("5,000 props in a line: " + ours.ToString("0") + " ms (Move It " + clock.Elapsed.TotalMilliseconds.ToString("0") + ").");
        }
    }
}
