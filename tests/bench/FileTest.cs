using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Xml.Serialization;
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
    /// Selections in files: with the buttons and the mouse, and both ways between this mod and the real Move It. What comes from a file has to be the
    /// same as a copy of the first one.
    /// </summary>
    public class FileTest : CopyTest
    {
        protected override IEnumerator Play()
        {
            Build();
            More();
            CityData data = new CityData();
            data.OnCreated(new SelectTest.CityFile());
            data.OnLoadData();
            yield return StartMod();
            Neighbour.Draws = System.Threading.Thread.CurrentThread.ManagedThreadId;
            Others.Add(typeof(Neighbour.Factory));
            Colors.Store[_all[2].Prop] = 0x123456;
            City.Look(new Vector3(110f, City.Ground, 0f), 520f, 50f, 0f);
            Mod.Use(Mode.Move);
            yield return Buttons();
            yield return Strange();
            SelectTest.WakeMoveIt();
            CS1Select.Link.Link.Connect();
            MoveItLink.InUse = delegate { return false; };
            MoveItTool.Integrations.Add(Neighbour.One);
            Directory.CreateDirectory(MoveItTool.saveFolder);
            Check(Path.GetFullPath(MoveItTool.saveFolder) == Path.GetFullPath(CS1Select.Mod.SavedPath), "the folder is Move It's: " + MoveItTool.saveFolder);
            yield return BothWays();
            Check(Neighbour.Wrong.Count == 0 && Neighbour.Pastes > 0, "the other mod is asked as it should be: " + string.Join(", ", Neighbour.Wrong.ToArray()));
            yield return Large();
            yield return StopMod();
        }

        private IEnumerator Use(UIButton button, params KeyCode[] keys)
        {
            yield return Point(button);
            Input.Keys = keys;
            yield return Press(true); yield return Press(false);
            Input.Keys = new KeyCode[0];
            yield return Done();
        }

        private IEnumerator Buttons()
        {
            City_ start = All_();
            InstanceID[] some = { _all[2], _plain, _straight };
            Mod.Select(some); yield return Frames(2);
            yield return Use(Button(Text.Files));
            bool history = false, none = false;
            foreach (UILabel l in All<UILabel>(Root)) { history |= l.text == Text.History; none |= l.text == Text.NoFiles; }
            Check(none && !history, "the files take the place of the history");
            UITextField name = null;
            foreach (UITextField f in All<UITextField>(Root)) if (f.maxLength == SavedFiles.Longest) name = f;
            yield return Use(Button(Text.Save));
            Check(Help == Text.BadName, "it asks for a name: " + Help);
            name.text = "My street"; yield return Frames(2);
            yield return Use(Button(Text.Save));
            Check(Mod.Files.Has("My street") && Help == "My street is saved.", "it is saved: " + Help);
            Check(Only(some), "the same is selected: " + Chosen);
            DateTime first = File.GetLastWriteTime(Path.Combine(CS1Select.Mod.SavedPath, "My street.xml"));
            yield return Use(Button(Text.Save));
            Check(Help == Text.SureSave && File.GetLastWriteTime(Path.Combine(CS1Select.Mod.SavedPath, "My street.xml")) == first, "it asks before it replaces a file: " + Help);
            yield return Use(Button(Text.Save));
            Check(Help == "My street is saved." && File.GetLastWriteTime(Path.Combine(CS1Select.Mod.SavedPath, "My street.xml")) != first, "and replaces it the second time: " + Help);
            for (int i = 0; i < 9; i++) Mod.Save("Station and a street with a very long name number " + i);
            yield return Done();
            yield return PointAway();
            yield return Shoot("1 files");
            string cut = "";
            Rect all = Place(Root);
            foreach (UILabel l in All<UILabel>(Root)) if (!Fits(l, l.text)) cut += " | " + l.text;
            foreach (UIButton b in All<UIButton>(Root)) if (!Fits(b, b.text)) cut += " | " + b.text;
            foreach (UIComponent c in All<UIButton>(Root)) { Rect r = Place(c); if (r.xMin < all.xMin || r.xMax > all.xMax || r.yMax > all.yMax) cut += " | at " + r; }
            Check(cut == "", "there is room for the files" + cut);
            UIButton top = null;
            foreach (UIButton b in All<UIButton>(Root)) if (b.text.StartsWith("Station") && (top == null || Place(b).yMin < Place(top).yMin)) top = b;
            yield return Point(top);
            Check(Help.StartsWith("Station and a street with a very long name number "), "the whole name is told: " + Help);
            // Down to the oldest one, and no further.
            for (int i = 0; i < 12; i++) yield return Wheel(-1f);
            yield return Frames(2);
            Check(Array.Exists(new List<UIButton>(All<UIButton>(Root)).ToArray(), delegate(UIButton b) { return b.text == "My street"; }), "the wheel shows the oldest one");
            for (int i = 0; i < 9; i++) { Mod.Remove("Station and a street with a very long name number " + i); Mod.Remove("Station and a street with a very long name number " + i); }
            Check(Mod.Files.List().Count == 1, "nine are deleted again: " + Mod.Files.List().Count);
            Same(start, "files do nothing to the city");

            // Under the mouse, and with a click into the city.
            yield return Use(Button("My street"));
            Check(Mod.Carrying, "a click on a file puts it under the mouse");
            yield return Point(City.Land(-40f, -110f));
            yield return Shoot("2 a file under the mouse");
            yield return Press(true); yield return Press(false);
            yield return Done();
            List<string> loaded = Copies(start, true);
            Check(loaded.Count == 5 && Colors.Steps.Last.What == "Load 3 things" | Colors.Steps.Last.What == "Load 5 things", "it is made: " + loaded.Count + ", " + Colors.Steps.Last.What);
            InstanceID prop = Array.Find(Mod.Selection.All, delegate(InstanceID i) { return i.Type == InstanceType.Prop; });
            Check(!prop.IsEmpty && Colors.Store[prop.Prop] == 0x123456, "the color is in the file");
            City_ made = All_();
            Mod.Undo(); yield return Done();
            Same(start, "a file is taken back");
            Mod.Redo(); yield return Done();
            Same(made, "and made again");
            Mod.Undo(); yield return Done();

            // Where it was. The first ones are deleted before, and the street has to be the same as before.
            Mod.Selection.Set(some); Mod.Delete(); yield return Done();
            City_ less = All_();
            yield return Use(Button("My street"), KeyCode.LeftShift);
            Check(!Mod.Carrying, "with Shift there is nothing under the mouse");
            string where = "";
            foreach (InstanceID id in Mod.Selection.All)
            {
                float[] best = null;
                foreach (KeyValuePair<string, float[]> k in start.Places) if (Vector3.Distance(new Vector3(k.Value[0], k.Value[1], k.Value[2]), Things.At(id)) < 0.05f) best = k.Value;
                if (best == null && id.Type != InstanceType.NetSegment) where += " " + id.Type + " at " + Things.At(id);
            }
            Check(where == "" && Mod.Selection.Count >= 3, "with Shift it comes where it was:" + where);
            Mod.Undo(); yield return Done(); Same(less, "and is taken back");
            Mod.Undo(); yield return Done(); Same(start, "and everything is as before");

            // A station that has lost its place at the player's road comes back to it, and the road is still there when that is taken back.
            Mod.Selection.Set(new InstanceID[] { _stop });
            Mod.Save("Station"); yield return Done();
            City_ with = All_();
            InstanceID own = InstanceID.Empty;
            NetNode[] nodes = NetManager.instance.m_nodes.m_buffer;
            for (ushort k = BuildingManager.instance.m_buildings.m_buffer[_stop.Building].m_netNode; k != 0; k = nodes[k].m_nextBuildingNode)
                for (int i = 0; i < 8; i++) { ushort s = nodes[k].GetSegment(i); if (s != 0 && (NetManager.instance.m_segments.m_buffer[s].m_flags & NetSegment.Flags.Untouchable) == 0) own = Road(s); }
            Check(!own.IsEmpty, "the station is tied to a road");
            foreach (bool joins in new bool[] { true, false })
            {
                Now.Join = joins;
                Mod.Load("Station", true); yield return Done();
                Check(Things.There(own), "a second station in the same place leaves the player's road");
                Mod.Undo(); yield return Done();
                Same(with, "a second station in the same place is taken back" + (joins ? ", joined" : ""));
            }
            // On a road and across it, where the game would cut the road in two.
            Motion[] across = { new Motion(30f, 0f, 120f, 0f), new Motion(24f, 0f, 90f, 1.5708f), new Motion(37f, 0f, 104f, 1f) };
            for (int i = 0; i < 6; i++)
            {
                Now.Join = i % 2 == 0;
                Blueprint b = Blueprint.ToCopy(new InstanceID[] { _stop });
                Mod.Place(b, new Placing { Middle = b.Middle, Motion = across[i / 2], Follow = true }); yield return Done();
                Check(Things.There(_straight), "a station over a road leaves the road");
                if (i == 2) { yield return PointAway(); yield return Shoot("3 a station across a road"); }
                Mod.Undo(); yield return Done();
                Same(with, "a station over a road is taken back, " + i);
            }
            Now.Join = true;
            // Only the station goes, and the road ends there by itself.
            NetSegment road = NetManager.instance.m_segments.m_buffer[own.NetSegment];
            Vector3 a = nodes[road.m_startNode].m_position, z = nodes[road.m_endNode].m_position;
            Mod.Selection.Set(new InstanceID[] { _stop }); Mod.Delete(); yield return Done();
            ushort from = City.Node(_road, a), to = City.Node(_road, z);
            InstanceID again = Road(City.Segment(_road, from, to, z - a, a - z));
            City.Finish();
            City_ alone = All_();
            Mod.Load("Station", true); yield return Done();
            int tied = nodes[NetManager.instance.m_segments.m_buffer[again.NetSegment].m_startNode].CountSegments() + nodes[NetManager.instance.m_segments.m_buffer[again.NetSegment].m_endNode].CountSegments();
            Check(Things.There(again) && tied == 3, "the station is tied to the road that was there: " + tied);
            yield return PointAway();
            yield return Shoot("3 a station at a road");
            Mod.Undo(); yield return Done();
            Same(alone, "the station is taken back, and the road stays");
            Mod.Selection.Set(new InstanceID[] { again }); Mod.Delete(); yield return Done();
            Mod.Undo(); yield return Done();
            Mod.Files.Remove("Station");
            NetManager.instance.ReleaseSegment(again.NetSegment, false);
            City.Finish();
            Mod.Undo(); yield return Done();
            Same(with, "and the first station is back");
            Mod.Undo(); yield return Done();

            // Deleting it.
            UIButton cross = null;
            Rect row = Place(Button("My street"));
            foreach (UIButton b in All<UIButton>(Root)) { Rect r = Place(b); if (r.xMin >= row.xMax - 1f && Mathf.Abs(r.center.y - row.center.y) < 6f) cross = b; }
            yield return Use(cross);
            Check(Mod.Files.Has("My street") && Help == string.Format(Text.SureRemove, "My street"), "it asks before it deletes: " + Help);
            yield return Use(cross);
            Check(!Mod.Files.Has("My street"), "and deletes it the second time: " + Help);
            yield return Use(Button(Text.Files));
            history = false;
            foreach (UILabel l in All<UILabel>(Root)) history |= l.text == Text.History;
            Check(history, "the history is back");
        }

        /// <summary>Files from another city, and files that are wrong.</summary>
        private IEnumerator Strange()
        {
            City_ start = All_();
            InstanceID[] set = { _all[1], _all[2], _all[7], _plain, _stop, _straight };
            Mod.Selection.Set(set);
            Mod.Save("Here"); yield return Done();
            bool follow = Now.FollowLand, snap = Now.Snap;
            Now.Snap = false;
            List<string>[] made = new List<string>[4];
            for (int i = 0; i < 4; i++)
            {
                // From a map where the land is 100 m higher.
                Saved s = Mod.Files.Load("Here");
                if (i % 2 == 1)
                {
                    s.Land += 100f; s.Middle.Y += 100f;
                    foreach (SavedThing t in s.Things) Lift(t);
                    Mod.Files.Save("There", s);
                }
                Now.FollowLand = i < 2;
                Mod.Load(i % 2 == 1 ? "There" : "Here", false);
                yield return Point(City.Land(-40f, -110f));
                yield return Press(true); yield return Press(false);
                yield return Done();
                made[i] = Copies(start, true);
                Mod.Undo(); yield return Done();
                Same(start, "it is taken back");
            }
            Now.FollowLand = follow; Now.Snap = snap;
            Check(made[0].Count > 6 && Unlike(made[0], made[1]) == "", "from higher land, over the land: " + Unlike(made[0], made[1]));
            Check(Unlike(made[2], made[3]) == "", "from higher land, as a whole: " + Unlike(made[2], made[3]));

            Saved other = Mod.Files.Load("Here");
            foreach (SavedThing t in other.Things) if (t.Sort == Sort.Prop) t.What = "999.Gone_Data";
            Mod.Files.Save("Gone", other);
            Mod.Load("Gone", true); yield return Done();
            Check(Mod.Message == "1 asset is missing: 999.Gone_Data", "it tells what is missing: " + Mod.Message);
            Check(!Array.Exists(Mod.Selection.All, delegate(InstanceID i) { return i.Type == InstanceType.Prop; }) && Mod.Selection.Count > 2, "and makes the rest");
            Mod.Undo(); yield return Done();
            Same(start, "it is taken back");
            foreach (SavedThing t in other.Things) t.What = "999.Gone_Data";
            Mod.Files.Save("Gone", other);
            Mod.Load("Gone", false); yield return Done();
            Check(!Mod.Carrying && Mod.Message.StartsWith("Nothing in it"), "nothing in it can be made: " + Mod.Message);
            string[] wrong = { "", "<Selection>", "<a/>", File.ReadAllText(Path.Combine(CS1Select.Mod.SavedPath, "Here.xml")).Substring(0, 3000) };
            foreach (string text in wrong)
            {
                File.WriteAllText(Path.Combine(CS1Select.Mod.SavedPath, "Wrong.xml"), text);
                Mod.Load("Wrong", false); yield return Done();
                Check(!Mod.Carrying && Mod.Message == Text.CannotLoad, "a damaged file is refused: " + Mod.Message);
            }
            Same(start, "nothing has happened in the city");
        }

        private static void Lift(SavedThing t)
        {
            t.At.Y += 100f;
            if (t.Sort != Sort.Segment) t.Land += 100f;
            foreach (SavedThing i in t.Inside) Lift(i);
        }

        /// <summary>The file from the one is read by the other. Four ways, and all have to give the same.</summary>
        private IEnumerator BothWays()
        {
            string[] names;
            InstanceID[][] sets = Sets(out names);
            Motion[] moves = { new Motion(23f, 0f, -211f, 0f), new Motion(-60f, 0f, -190f, 0.7f) };
            foreach (KeyValuePair<string, string> k in Portrait()) { string[] w = k.Key.Split(' '); uint i = uint.Parse(w[1]); Neighbour.Known[w[0] == "house" ? House((ushort)i) : w[0] == "node" ? Node((ushort)i) : w[0] == "road" ? Road((ushort)i) : w[0] == "prop" ? Prop((ushort)i) : Tree(i)] = k.Key; }
            NetTool.m_zoneGridFlags = NetSegment.Flags2.ZoneNone;
            City_ start = All_();
            for (int i = 0; i < sets.Length; i++)
            {
                if (names[i] == "a node") continue;
                // The parts of this one were put there by the test, and Move It makes the parts a building has when it is new.
                bool theirs = names[i] != "a building with parts" && names[i] != "a node inside a building";
                List<InstanceID> set = new List<InstanceID>(sets[i]);
                if (theirs) set.Remove(_whole);
                Mod.Selection.Set(set);
                Mod.Save("Ours"); if (Mod.Files.Has("Ours")) Mod.Save("Ours");
                yield return Done();
                if (names[i] == "a node inside a building") { Check(Blueprint.ToCopy(set).Count == 0, "a node inside a building is nothing by itself"); continue; }
                if (theirs)
                {
                    HashSet<Instance> all = new HashSet<Instance>();
                    foreach (InstanceID id in set) all.Add(id);
                    MoveIt.Action.selection = all;
                    Check(MoveItTool.instance.Export("Theirs"), "Move It saves " + names[i]);
                    if (names[i] == "a mixture") Note("A file of ours has " + new FileInfo(Path.Combine(MoveItTool.saveFolder, "Ours.xml")).Length + " bytes, and one of Move It's " + new FileInfo(Path.Combine(MoveItTool.saveFolder, "Theirs.xml")).Length + ".");
                }
                for (int j = 0; j < moves.Length; j++)
                    for (int follow = 0; follow < 2; follow++)
                    {
                        string what = names[i] + (j == 1 ? ", turned" : "") + (follow == 1 ? ", over the land" : ", own height");
                        Blueprint plain = Blueprint.ToCopy(set);
                        Placing where = new Placing { Middle = plain.Middle, Motion = moves[j], Follow = follow == 1 };
                        plain.Ask();
                        Mod.Place(plain, where); yield return Done();
                        List<string> copy = Copies(start, true), rules = Rules(start);
                        Mod.Undo(); yield return Done();
                        foreach (string file in theirs ? new string[] { "Ours", "Theirs" } : new string[] { "Ours" })
                        {
                            List<string> missing = new List<string>();
                            Blueprint b = Blueprint.Read(Mod.Files.Load(file), missing);
                            Check(missing.Count == 0 && b.Loaded, "nothing is missing: " + string.Join(", ", missing.ToArray()));
                            if (file == "Ours") Check((b.Middle - plain.Middle).magnitude < 0.01f && b.Count == plain.Count, "the middle and the number are the same");
                            Mod.Place(b, where); yield return Done();
                            Check(((CityStep)Colors.Steps.Last).Failed == 0, what + " is made: " + ((CityStep)Colors.Steps.Last).Error);
                            string unlike = Unlike(copy, Copies(start, true));
                            Check(unlike == "", what + " from " + file + " is like a copy: " + unlike);
                            string told = string.Join(" | ", rules.ToArray()), now = string.Join(" | ", Rules(start).ToArray());
                            // Move It's files have no roads inside buildings.
                            if (file == "Ours" || !set.Contains(_stop)) Check(told == now, what + " from " + file + " has what the other mod knows: " + told + " and " + now);
                            Mod.Undo(); yield return Done();
                            Same(start, what + " from " + file + " is taken away");
                        }
                        if (theirs)
                        {
                            // Move It reads our file, in its own way.
                            MoveIt.Selection read;
                            using (FileStream f = new FileStream(Path.Combine(MoveItTool.saveFolder, "Ours.xml"), FileMode.Open)) read = (MoveIt.Selection)new XmlSerializer(typeof(MoveIt.Selection)).Deserialize(f);
                            Check(read.states != null && read.states.Length > 0 && Array.TrueForAll(read.states, delegate(InstanceState s) { return s.Info.Prefab != null; }), "Move It can read " + names[i]);
                            CloneActionImport d = new CloneActionImport(read.states, plain.Middle) { moveDelta = new Vector3(moves[j].X, 0f, moves[j].Z), angleDelta = moves[j].Angle, followTerrain = follow == 1 };
                            ActionQueue.instance.Push(d);
                            ActionQueue.instance.Do();
                            yield return Frames(4);
                            string unlike = Unlike(copy, Copies(start, false));
                            Check(unlike == "", what + " from our file is the same in Move It: " + unlike);
                            if (names[i] == "a prop")
                            {
                                string color = "";
                                foreach (string k in News(start, All_())) color += All_().Rest[k];
                                Check(color.EndsWith("color " + 0x123456), "Move It gets the color from our file: " + color);
                            }
                            ActionQueue.instance.Undo();
                            yield return Frames(4);
                            string left = Differ(start, All_());
                            if (left != "") { Note("Move It itself does not take away " + what + ": " + left); start = All_(); }
                        }
                        if (City.Errors.Count > 0) yield break;
                    }
            }
        }

        /// <summary>What the other mod knows about the new things.</summary>
        private List<string> Rules(City_ before)
        {
            List<string> all = new List<string>();
            foreach (string k in News(before, All_()))
            {
                string[] w = k.Split(' ');
                uint i = uint.Parse(w[1]);
                string t;
                if (Neighbour.Known.TryGetValue(w[0] == "house" ? House((ushort)i) : w[0] == "node" ? Node((ushort)i) : w[0] == "road" ? Road((ushort)i) : w[0] == "prop" ? Prop((ushort)i) : Tree(i), out t)) all.Add(t);
            }
            all.Sort(StringComparer.Ordinal);
            // The numbers can be used again.
            foreach (InstanceID id in new List<InstanceID>(Neighbour.Known.Keys)) if (before.Rest.ContainsKey((id.Type == InstanceType.Building ? "house " : id.Type == InstanceType.NetNode ? "node " : id.Type == InstanceType.NetSegment ? "road " : id.Type == InstanceType.Prop ? "prop " : "tree ") + id.Index) == false) Neighbour.Known.Remove(id);
            return all;
        }

        private IEnumerator Large()
        {
            List<InstanceID> many = new List<InstanceID>();
            for (int i = 0; i < 5000; i++) many.Add(Prop(SelectTest.Prop(_bench, City.Land(-200f + i % 100 * 3f, -200f + i / 100 * 3f))));
            City.Finish();
            Blueprint b = Blueprint.ToCopy(many);
            b.Ask();
            System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
            Mod.Files.Save("Large", b.Write());
            long save = clock.ElapsedMilliseconds; clock.Reset(); clock.Start();
            Blueprint r = Blueprint.Read(Mod.Files.Load("Large"), new List<string>());
            long load = clock.ElapsedMilliseconds;
            HashSet<Instance> all = new HashSet<Instance>();
            foreach (InstanceID id in many) all.Add(id);
            MoveIt.Action.selection = all;
            clock.Reset(); clock.Start();
            MoveItTool.instance.Export("Large theirs");
            long theirSave = clock.ElapsedMilliseconds; clock.Reset(); clock.Start();
            using (FileStream f = new FileStream(Path.Combine(MoveItTool.saveFolder, "Large theirs.xml"), FileMode.Open)) new XmlSerializer(typeof(MoveIt.Selection)).Deserialize(f);
            Note("5000 props are saved in " + save + " ms and read in " + load + " ms. Move It: " + theirSave + " and " + clock.ElapsedMilliseconds + " ms.");
            Check(r.Count == 5000, "all are in the file");
            yield return null;
        }
    }
}
