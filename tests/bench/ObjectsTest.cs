using System;
using System.Collections;
using System.Collections.Generic;
using ColossalFramework.UI;
using CS1Select;
using UnityEngine;
using Api = CS1ProceduralObjects.Api;
using Input = CS1Select.Input;
using Motion = CS1Select.Motion;
using Objects = CS1Select.Objects;
using Theirs = CS1ProceduralObjects.Controller;
using Things = CS1Select.Things;

namespace Bench
{
    /// <summary>
    /// The real mod Procedural Objects runs next to this one, and its objects are selected, moved, turned, copied, deleted and arranged together with
    /// what belongs to the game. Taking it back has to give exactly the same objects.
    /// </summary>
    public class ObjectsTest : CopyTest
    {
        /// <summary>What a city stores for mods.</summary>
        private class Shelf : CS1ProceduralObjects.IStorage
        {
            public readonly Dictionary<string, byte[]> All = new Dictionary<string, byte[]>();
            public string[] Names() { return new List<string>(All.Keys).ToArray(); }
            public byte[] Load(string name) { byte[] b; return All.TryGetValue(name, out b) ? b : null; }
            public void Save(string name, byte[] data) { All[name] = data; }
            public void Erase(string name) { All.Remove(name); }
        }

        private int _alone, _red, _blue, _cube, _low;

        private static InstanceID Id(int n) { return new InstanceID { NetLane = (uint)n + 1 }; }
        private static Vector3 At(int n) { return Api.GetPosition(n); }
        private static Vector3 On(int n) { return At(n) + Vector3.up * 3f; }
        private static CS1ProceduralObjects.StoredObject Raw(int n) { return Theirs.Current.Studio.Record.Objects.Find(delegate(CS1ProceduralObjects.StoredObject o) { return o.Id == n; }); }

        /// <summary>Everything the other mod would save, for each object.</summary>
        private static Dictionary<string, string> State()
        {
            Dictionary<string, string> all = new Dictionary<string, string>();
            foreach (int n in Api.All)
            {
                Vector3 p = At(n), s = Api.GetSize(n);
                Quaternion q = Api.GetRotation(n);
                CS1ProceduralObjects.StoredObject o = Raw(n);
                all["object " + n] = Api.GetAsset(n) + " " + p.x + " " + p.y + " " + p.z + " turned " + q.x.ToString("0.00000") + " " + q.y.ToString("0.00000") + " " + q.z.ToString("0.00000") + " " + q.w.ToString("0.00000") + " size " + s + " color " + Api.GetColor(n) + " group " + o.InGroup + " " + o.Group;
            }
            return all;
        }

        private static string Differ(Dictionary<string, string> a, Dictionary<string, string> b)
        {
            string all = "";
            foreach (KeyValuePair<string, string> k in a) { string t; if (!b.TryGetValue(k.Key, out t)) all += "; " + k.Key + " is gone"; else if (t != k.Value) all += "; " + k.Key + ": " + k.Value + " | " + t; }
            foreach (string k in b.Keys) if (!a.ContainsKey(k)) all += "; " + k + " is new";
            return all;
        }

        private class Moment_ { public City_ City; public Dictionary<string, string> Objects; }
        private Moment_ Now_() { return new Moment_ { City = All_(), Objects = State() }; }
        private void Same(Moment_ a, string what) { Same(a.City, what); string d = Differ(a.Objects, State()); Check(d == "", what + ", the objects:" + d); }

        /// <summary>What was done is taken back, done again, and taken back.</summary>
        private IEnumerator Around_(Moment_ start, string what)
        {
            Moment_ done = Now_();
            Check(Differ(start.Objects, done.Objects) != "", what + " does something");
            Mod.Undo(); yield return Done();
            Same(start, what + " is taken back");
            Mod.Redo(); yield return Done();
            Same(done, what + " is done again");
            Mod.Undo(); yield return Done();
            Same(start, what + " is taken back once more");
        }

        private IEnumerator Clicks(Vector3 at, params KeyCode[] keys)
        {
            yield return Point(at);
            Input.Keys = keys;
            yield return Press(true); yield return Press(false);
            Input.Keys = new KeyCode[0];
            yield return null;
        }

        protected override IEnumerator Play()
        {
            Build();
            // The other mod wants a picture on everything.
            _bench.m_material = new Material(Shader.Find("Legacy Shaders/Diffuse"));
            yield return StartMod();
            City.Look(new Vector3(110f, City.Ground, 0f), 520f, 50f, 0f);
            Mod.Use(Mode.Move);
            yield return Frames(3);
            Check(!Objects.Ready && !Objects.There(Id(0)) && Mod.Settings.Filter.Has(Kind.Objects), "without the other mod there are none");
            yield return Shoot("1 without the other mod");
            // It can start later than ours.
            CS1ProceduralObjects.Assets.Shaders = delegate(string name) { return Shader.Find("Legacy Shaders/Diffuse"); };
            CS1ProceduralObjects.Ground.Water = delegate(Vector3 at) { return CS1ProceduralObjects.Ground.Height(at); };
            CS1ProceduralObjects.City.Read(new Shelf());
            Theirs.Begin();
            Check(Api.IsReady, "the other mod is ready");
            // In the game it has a small file for Move It and Find It, and then it moves objects in a quicker way. One screen tries that, the other without.
            if (Setup[0].StartsWith("1920")) Bridge();
            Note(Theirs.Current.Outside != null ? "Objects are moved in the quick way." : "Objects are moved in the plain way.");
            yield return Wait(3.5f);
            Check(Objects.Ready, "and is found");
            Make();
            yield return Clicking();
            yield return Drawing();
            yield return Dragging();
            yield return Turning();
            yield return Copying();
            yield return Deleting_();
            yield return Arranging();
            yield return Below();
            yield return Saving();
            yield return Speed_();
            yield return Without();
            yield return StopMod();
            Check(!Work.Busy && !Objects.Ready, "nothing is left when the city closes");
        }

        private static void Bridge()
        {
            object there = Array.Find(typeof(CS1ProceduralObjects.Outside).GetConstructors(Hidden | System.Reflection.BindingFlags.Public), delegate(System.Reflection.ConstructorInfo c) { return c.GetParameters().Length == 2; }).Invoke(new object[] { Theirs.Current, Theirs.Current.Studio.Record });
            typeof(Theirs).GetProperty("Outside").GetSetMethod(true).Invoke(Theirs.Current, new object[] { there });
            Theirs.Current.gameObject.AddComponent<Ticks>();
        }

        /// <summary>What the small file does in each frame.</summary>
        private class Ticks : MonoBehaviour { private void LateUpdate() { if (Theirs.Current != null && Theirs.Current.Outside != null) Theirs.Current.Outside.Tick(); } }

        private void Make()
        {
            const string asset = "123.Bench_Data";
            _alone = Api.Make(asset, false, City.Land(-120f, -110f), Quaternion.Euler(0f, 30f, 0f));
            _red = Api.Make(asset, false, City.Land(-60f, -110f), Quaternion.Euler(10f, 70f, 5f));
            _blue = Api.Make(asset, false, City.Land(-40f, -110f) + Vector3.up * 4f, Quaternion.identity);
            _cube = Api.Make("Cube", false, City.Land(0f, -110f), Quaternion.Euler(0f, 45f, 0f));
            _low = Api.Make(asset, false, City.Land(40f, -110f) + Vector3.down * 30f, Quaternion.identity);
            Check(_alone >= 0 && _red >= 0 && _blue >= 0 && _cube >= 0 && _low >= 0, "five objects are made");
            Api.SetColor(_red, Color.red); Api.SetColor(_blue, Color.blue);
            CS1ProceduralObjects.StoredObject root = Raw(_red), other = Raw(_blue);
            root.InGroup = other.InGroup = true;
            root.Group = CS1ProceduralObjects.StoredObject.Root;
            other.Group = _red;
            Check(Api.GetGroup(_blue).Length == 2, "two of them are a group");
        }

        private IEnumerator Clicking()
        {
            yield return Point(On(_alone));
            yield return Shoot("2 an object under the mouse");
            yield return Clicks(On(_alone));
            Check(Only(Id(_alone)), "a click selects an object: " + Chosen);
            yield return Clicks(On(_blue));
            Check(Only(Id(_red), Id(_blue)), "a click on one in a group selects the group: " + Chosen);
            yield return Clicks(On(_alone), KeyCode.LeftShift);
            Check(Only(Id(_red), Id(_blue), Id(_alone)), "shift adds one: " + Chosen);
            yield return Clicks(On(_red), KeyCode.LeftShift);
            Check(Only(Id(_alone)), "and takes the whole group away: " + Chosen);
            yield return Take(_plain, KeyCode.LeftShift);
            Check(Only(Id(_alone), _plain), "together with a house: " + Chosen);
            yield return Shoot("3 an object and a house");
            Mod.Parts = true;
            yield return Clicks(On(_blue));
            Check(Only(Id(_blue)), "with parts a group can be split: " + Chosen);
            Mod.Parts = false;
            yield return Clicks(City.Land(40f, -110f));
            Check(Only(Id(_blue)), "one below the land is not taken for the land: " + Chosen);
            Filter filter = Mod.Settings.Filter;
            filter.Turn(Kind.Objects);
            yield return Clicks(On(_alone));
            Check(Only(Id(_blue)), "with objects off a click finds none: " + Chosen);
            filter.Turn(Kind.Objects);
            filter.Only(Kind.Objects);
            yield return Clicks(Over(_plain));
            Check(Only(Id(_blue)), "with only objects a house is left: " + Chosen);
            yield return Clicks(On(_alone));
            Check(Only(Id(_alone)), "and an object is found: " + Chosen);
            filter.Only(Kind.Objects);
            // One that hangs just inside the wall that the game thinks of.
            Vector3 was = At(_alone);
            Vector3 front = Over(_all[2]);
            Api.SetPosition(_alone, Things.At(_all[2]) + new Vector3(0f, 0f, -1f));
            yield return Clicks(front);
            Check(Only(Id(_alone)), "the nearest is taken, also when a prop is behind it: " + Chosen);
            Api.SetPosition(_alone, was);
            yield return Clicks(front);
            Check(Only(_all[2]), "and the prop when it is gone: " + Chosen);
        }

        private IEnumerator Drawing()
        {
            Filter filter = Mod.Settings.Filter;
            // A corner of a road lies there too.
            filter.Turn(Kind.Nodes); filter.Turn(Kind.Segments);
            yield return Drag(City.Land(-150f, -30f), City.Land(-50f, -130f));
            yield return Shoot("4 rectangle");
            yield return Press(false);
            yield return Frames(3);
            Check(Only(Id(_alone), Id(_red), Id(_blue), _all[0]), "a rectangle takes objects, the rest of their groups, and props: " + Chosen);
            Input.Keys = new KeyCode[] { KeyCode.LeftAlt };
            yield return Drag(City.Land(-150f, -90f), City.Land(-100f, -130f));
            yield return Press(false);
            Input.Keys = new KeyCode[0];
            yield return Frames(3);
            Check(Only(Id(_red), Id(_blue), _all[0]), "with Alt it takes away: " + Chosen);
            Mod.Undo(); yield return Done();
            Check(Only(Id(_alone), Id(_red), Id(_blue), _all[0]), "and that can be taken back: " + Chosen);
            filter.Turn(Kind.Nodes); filter.Turn(Kind.Segments);
        }

        private IEnumerator Dragging()
        {
            Moment_ start = Now_();
            Mod.Select(new InstanceID[] { Id(_alone), Id(_red), Id(_blue), _plain, _all[0] });
            Vector3 one = At(_alone), two = At(_blue), house = Things.At(_plain), prop = Things.At(_all[0]);
            yield return Drag(On(_alone), On(_alone) + new Vector3(37f, 0f, -21f));
            yield return Shoot("5 dragging");
            yield return Press(false);
            yield return Slow();
            Vector3 way = Things.At(_plain) - house;
            Check(way.magnitude > 30f && (At(_alone) - one - way).magnitude < 0.02f && (At(_blue) - two - way).magnitude < 0.02f && (Things.At(_all[0]) - prop - way).magnitude < 0.2f, "all go the same way: " + way + " " + (At(_alone) - one) + " " + (At(_blue) - two) + " " + (Things.At(_all[0]) - prop));
            yield return Around_(start, "dragging");
            // Pulling one that is not selected picks it up, with its group.
            Mod.Select(new InstanceID[] { _plain });
            yield return Drag(On(_red), On(_red) + new Vector3(-12f, 0f, 9f));
            yield return Press(false);
            yield return Slow();
            Check(Only(Id(_red), Id(_blue)) && (At(_blue) - two).magnitude > 10f, "pulling picks up a group: " + Chosen + " " + (At(_blue) - two));
            yield return Around_(start, "pulling a group");
            // Over a hill, with the land and without.
            foreach (bool follow in new bool[] { true, false })
            {
                yield return Step(new InstanceID[] { Id(_alone), _all[1] }, new Motion(0f, 5f, 480f, 0f), follow);
                float high = At(_alone).y - one.y - 5f, land = Placing.Land(At(_alone)) - Placing.Land(one);
                Check(Mathf.Abs(high - (follow ? land : 0f)) < 0.02f && (!follow || land > 1f), "it goes up" + (follow ? " with the land: " : ": ") + high + " and the land " + land);
                yield return Around_(start, "lifting");
            }
        }

        private IEnumerator Turning()
        {
            Moment_ start = Now_();
            Quaternion red = Api.GetRotation(_red);
            float house = Things.Angle(_plain), alone = Things.Angle(Id(_alone));
            Vector3 apart = At(_red) - Things.At(_plain);
            yield return Step(new InstanceID[] { Id(_alone), Id(_red), Id(_blue), _plain }, new Motion(11f, 0f, 7f, 0.6f), false);
            yield return Done();
            Check(Mathf.Abs(Mathf.DeltaAngle((Things.Angle(Id(_alone)) - alone) * Mathf.Rad2Deg, (Things.Angle(_plain) - house) * Mathf.Rad2Deg)) < 0.1f, "an object turns as much as a house");
            Vector3 now = At(_red) - Things.At(_plain), wanted = Quaternion.AngleAxis(0.6f * Mathf.Rad2Deg, Vector3.down) * apart;
            Check((now - wanted).magnitude < 0.05f, "around the same middle: " + now + " and " + wanted);
            Check(Quaternion.Angle(Api.GetRotation(_red), Quaternion.AngleAxis(0.6f * Mathf.Rad2Deg, Vector3.down) * red) < 0.1f, "one that leans still leans");
            yield return Shoot("6 turned");
            yield return Around_(start, "turning");
            // A turn that is asked for before the simulation has looked at anything.
            Mod.Selection.Set(new InstanceID[] { Id(_red), Id(_blue) });
            MoveStep s = new MoveStep(Mod.Selection.All);
            s.Want(new Motion(0f, 0f, 0f, 0.3f), false);
            Mod.Moved(s);
            yield return Done();
            Check(Quaternion.Angle(Api.GetRotation(_blue), Quaternion.AngleAxis(0.3f * Mathf.Rad2Deg, Vector3.down)) < 0.1f, "a turn waits for the middle");
            yield return Around_(start, "a quick turn");
        }

        private IEnumerator Copying()
        {
            Moment_ start = Now_();
            Mod.Select(new InstanceID[] { Id(_red), Id(_blue), Id(_cube), _all[2] });
            yield return Shortcut(KeyCode.LeftControl, KeyCode.C);
            yield return Done();
            Check(Mod.Carrying, "a copy hangs under the mouse");
            yield return Point(City.Land(-130f, -60f));
            Same(start, "nothing is made before the click");
            yield return Shoot("7 a copy under the mouse");
            yield return Press(true); yield return Press(false);
            yield return Done();
            List<InstanceID> made = Objects.Among(Mod.Selection.All);
            Check(Mod.Selection.Count == 4 && made.Count == 3 && Api.All.Length == start.Objects.Count + 3, "a click makes it: " + Chosen + ", " + Mod.Message);
            if (made.Count == 3)
            {
                int[] n = made.ConvertAll<int>(delegate(InstanceID i) { return (int)i.NetLane - 1; }).ToArray();
                Check(Api.GetColor(n[0]) == Color.red && Api.GetGroup(n[0]).Length == 2 && Array.IndexOf(Api.GetGroup(n[0]), _red) < 0, "the copies look the same and are a group of their own");
                Check((At(n[1]) - At(n[0]) - (At(_blue) - At(_red))).magnitude < 0.02f && Quaternion.Angle(Api.GetRotation(n[0]), Api.GetRotation(_red)) < 0.1f, "and stand as the first ones do");
                Vector3 prop = Things.At(Array.Find(Mod.Selection.All, delegate(InstanceID i) { return i.Type == InstanceType.Prop; }));
                Check((prop - At(n[0]) - (Things.At(_all[2]) - At(_red))).magnitude < 0.1f, "also next to the prop");
            }
            yield return Around_(start, "copying");
            Check(Only(Id(_red), Id(_blue), Id(_cube), _all[2]), "the first ones are selected again: " + Chosen);
            // A copy that has been moved, and is taken back and done again.
            Mod.Select(new InstanceID[] { Id(_alone) });
            Mod.Copy(); yield return Done();
            yield return Point(City.Land(-150f, -60f));
            yield return Press(true); yield return Press(false);
            yield return Done();
            yield return Step(Mod.Selection.All, new Motion(5f, 2f, 5f, 0.5f), false);
            yield return Done();
            Moment_ moved = Now_();
            Mod.Undo(); yield return Done();
            Mod.Undo(); yield return Done();
            Same(start, "only objects, copied and moved, are taken back");
            Mod.Redo(); yield return Done();
            Mod.Redo(); yield return Done();
            Same(moved, "and done again");
            Mod.Undo(); yield return Done();
            Mod.Undo(); yield return Done();
            Same(start, "and taken back");
        }

        private IEnumerator Deleting_()
        {
            Moment_ start = Now_();
            yield return Step(new InstanceID[] { Id(_red), Id(_blue) }, new Motion(3f, 1f, 4f, 0.2f), false);
            yield return Done();
            Moment_ moved = Now_();
            Mod.Select(new InstanceID[] { Id(_red), Id(_blue), _plain, _all[0] });
            Mod.Delete(); yield return Done();
            Check(!Api.Exists(_red) && !Api.Exists(_blue) && !Things.There(_plain) && Mod.Selection.Count == 0, "objects and a house are deleted: " + Chosen);
            yield return Around_(moved, "deleting");
            Check(Only(Id(_red), Id(_blue), _plain, _all[0]), "they are selected again: " + Chosen);
            // Somebody makes a new one while they are away, which can get the number of one of them.
            Mod.Redo(); yield return Done();
            int other = Api.Make("Cube", false, City.Land(70f, -110f), Quaternion.identity);
            Vector3 there = At(other);
            Mod.Undo(); yield return Done();
            List<InstanceID> back = Objects.Among(Mod.Selection.All);
            Check(back.Count == 2 && !back.Contains(Id(other)) && Api.All.Length == start.Objects.Count + 1, "with a new one in the city they come back too: " + Chosen + ", the new one is " + other);
            Note("The new one had number " + other + ", and the deleted ones had " + _red + " and " + _blue + ".");
            // The selection is a change of its own.
            Mod.Undo(); yield return Done();
            Mod.Undo(); yield return Done();
            Check(At(other) == there, "the new one stays where it is");
            if (back.Count == 2)
            {
                Check((At((int)back[0].NetLane - 1) - Place(start, _red)).magnitude < 0.001f && (At((int)back[1].NetLane - 1) - Place(start, _blue)).magnitude < 0.001f, "and what was done before the deletion is taken back");
                _red = (int)back[0].NetLane - 1; _blue = (int)back[1].NetLane - 1;
            }
            Api.Delete(other);
            // Somebody deletes one that is in the history.
            yield return Step(new InstanceID[] { Id(_cube), Id(_alone) }, new Motion(3f, 1f, 4f, 0.2f), false);
            Vector3 alone = At(_alone);
            object kept = Api.Keep(_cube);
            Api.Delete(_cube);
            Mod.Undo(); yield return Done();
            Check((At(_alone) - alone).magnitude > 4f, "one that is gone does not stop the others");
            Api.Restore(kept);
            Mod.Redo(); yield return Done();
            Mod.Undo(); yield return Done();
        }

        private static Vector3 Place(Moment_ m, int n) { string[] w = m.Objects["object " + n].Split(' '); return new Vector3(float.Parse(w[1]), float.Parse(w[2]), float.Parse(w[3])); }

        private IEnumerator Arranging()
        {
            Moment_ start = Now_();
            InstanceID[] some = { Id(_alone), Id(_blue), Id(_cube), _all[0] };
            Mod.Select(some);
            Mod.Ground(); yield return Done();
            Check(Mathf.Abs(At(_blue).y - TerrainManager.instance.SampleDetailHeight(At(_blue))) < 0.02f, "one in the air is put on the land: " + At(_blue).y);
            yield return Around_(start, "putting on the land");
            Mod.Selection.Set(new InstanceID[] { Id(_alone), Id(_red), Id(_blue), Id(_cube) });
            Mod.Line(true); yield return Done();
            Vector3 a = At(_alone), b = At(_blue), c = At(_cube);
            Check(Mathf.Abs((b.x - a.x) * (c.z - a.z) - (b.z - a.z) * (c.x - a.x)) < 1f, "they are in line");
            yield return Around_(start, "a line");
            Mod.Selection.Set(some);
            Mod.Chance(); yield return Done();
            Check(Quaternion.Angle(Api.GetRotation(_blue), Quaternion.identity) > 0.01f, "they turn by chance");
            yield return Around_(start, "turning by chance");
            // Mirrored in a road.
            Mod.Select(new InstanceID[] { Id(_red), Id(_blue), _plain });
            Mod.Mirror(); yield return Done();
            Check(Mod.Asks == Text.AskMirror, "a road is asked for");
            yield return Point(Over(_straight));
            yield return Shoot("8 mirrored");
            yield return Press(true); yield return Press(false);
            yield return Done();
            List<InstanceID> made = Objects.Among(Mod.Selection.All);
            Check(made.Count == 2 && Mathf.Abs(Objects.At(made[0]).z + At(_red).z) < 0.5f && Mathf.Abs(Objects.At(made[0]).x - At(_red).x) < 0.5f, "they are mirrored in it: " + Chosen + (made.Count > 0 ? " " + Objects.At(made[0]) + " of " + At(_red) : ""));
            yield return Around_(start, "mirroring");
        }

        /// <summary>The game does this when it draws, and that part is not here.</summary>
        private class Views : MonoBehaviour
        {
            private void LateUpdate()
            {
                foreach (string s in new string[] { "Mode", "SubMode" }) typeof(InfoManager).GetField("m_actual" + s, Hidden).SetValue(InfoManager.instance, typeof(InfoManager).GetField("m_current" + s, Hidden).GetValue(InfoManager.instance));
            }
        }

        private static InfoManager.InfoMode View { get { return InfoManager.instance.CurrentMode; } }

        private IEnumerator Below()
        {
            Mod.gameObject.AddComponent<Views>();
            NetInfo tunnel = Stage.Nets.Find(delegate(NetInfo n) { return n.name == "Basic Road Tunnel"; });
            Vector3 down = Vector3.down * 12f;
            ushort[] road = City.Road(tunnel, City.Land(-240f, -60f) + down, City.Land(-160f, -60f) + down);
            City.Finish();
            foreach (ushort k in new ushort[] { NetManager.instance.m_segments.m_buffer[road[0]].m_startNode, NetManager.instance.m_segments.m_buffer[road[0]].m_endNode }) NetManager.instance.m_nodes.m_buffer[k].m_flags |= NetNode.Flags.Underground;
            Moment_ start = Now_();
            Mod.Select(new InstanceID[] { _plain }); yield return Frames(2);
            Vector3 deep = Over(Road(road[0])), ring = City.Land(40f, -110f);
            yield return Clicks(deep);
            Check(Only(_plain), "a tunnel is not found from above: " + Chosen);
            InfoManager.instance.SetCurrentMode(InfoManager.InfoMode.Pollution, InfoManager.SubInfoMode.Default);
            yield return Frames(2);
            yield return Point(deep);
            Input.Keys = new KeyCode[] { KeyCode.U }; Input.PressedAt = Time.frameCount + 1;
            yield return Frames(4);
            Check(View == InfoManager.InfoMode.Underground, "U shows what is below: " + View);
            yield return Shoot("11 below");
            yield return Press(true); yield return Press(false);
            yield return Frames(2);
            Check(Only(Road(road[0])), "and a tunnel can be selected: " + Chosen);
            yield return Point(ring);
            yield return Press(true); yield return Press(false);
            yield return Frames(2);
            Check(Only(Id(_low)), "a buried object is selected by its ring: " + Chosen);
            // Straight at it, beside the ring.
            yield return Point(Over(_plain));
            yield return Press(true); yield return Press(false);
            yield return Clicks(On(_alone), KeyCode.U);
            Check(Only(Id(_low)), "what is above is left: " + Chosen);
            Input.Keys = new KeyCode[0];
            yield return Frames(3);
            Check(View == InfoManager.InfoMode.Pollution, "the view from before comes back: " + View);
            InfoManager.instance.SetCurrentMode(InfoManager.InfoMode.None, InfoManager.SubInfoMode.Default);
            yield return Frames(2);
            // With the button.
            UIButton button = null;
            foreach (UIButton b in All<UIButton>(Root)) if (b.text == Text.Under) button = b;
            yield return Click(button);
            yield return Frames(2);
            Check(View == InfoManager.InfoMode.Underground && Mod.Underground.Kept, "the button shows it too");
            Mod.Select(new InstanceID[] { _plain });
            yield return Drag(City.Land(-250f, -40f), City.Land(60f, -130f));
            yield return Shoot("12 rectangle below");
            yield return Press(false);
            yield return Frames(3);
            HashSet<InstanceID> got = new HashSet<InstanceID>(Mod.Selection.All);
            Check(got.Contains(Id(_low)) && got.Contains(Road(road[0])) && !got.Contains(Id(_alone)) && !got.Contains(_all[0]), "a rectangle takes only what is below: " + Chosen);
            NetSegment s = NetManager.instance.m_segments.m_buffer[road[0]];
            Mod.Select(new InstanceID[] { Id(_low), Road(road[0]), Node(s.m_startNode), Node(s.m_endNode) });
            Vector3 low = At(_low), node = Things.At(Node(s.m_startNode));
            yield return Drag(ring, ring + new Vector3(20f, 0f, -15f));
            yield return Shoot("13 dragging below");
            yield return Press(false);
            yield return Slow();
            Vector3 way = At(_low) - low;
            Check(way.magnitude > 20f && Mathf.Abs(way.y) < 0.05f && (Things.At(Node(s.m_startNode)) - node - way).magnitude < 0.1f, "they are dragged together, as deep as before: " + way + " " + (Things.At(Node(s.m_startNode)) - node));
            yield return Around_(start, "dragging below");
            Input.Keys = new KeyCode[] { KeyCode.U }; Input.PressedAt = Time.frameCount + 1;
            yield return Frames(4);
            Check(View == InfoManager.InfoMode.None && Mod.Underground.Kept, "with the button on, U shows the land");
            Input.Keys = new KeyCode[0];
            yield return Frames(3);
            Check(View == InfoManager.InfoMode.Underground, "and then what is below again");
            // The player opens another view.
            InfoManager.instance.SetCurrentMode(InfoManager.InfoMode.Traffic, InfoManager.SubInfoMode.Default);
            yield return Frames(3);
            Check(View == InfoManager.InfoMode.Traffic && !Mod.Underground.Kept, "another view turns the button off, and stays");
            Mod.Underground.Kept = true; yield return Frames(3);
            Mod.Use(Mode.None); yield return Frames(3);
            Check(View == InfoManager.InfoMode.None && !Mod.Underground.Kept, "it is over when the tool is put away: " + View);
            Mod.Use(Mode.Move); yield return Frames(3);
        }

        private IEnumerator Saving()
        {
            Mod.Select(new InstanceID[] { Id(_red), _all[0] });
            Mod.Save("With an object"); yield return Done();
            Check(Mod.Message == string.Format(Text.DidSaveRest, "With an object"), "the player is told that it is without them: " + Mod.Message);
            yield return Shoot("9 saved without");
            Mod.Select(new InstanceID[] { Id(_red) });
            Mod.Save("Only an object"); yield return Done();
            Check(Mod.Message == Text.OnlyObjects && !Mod.Files.Has("Only an object"), "and nothing is saved when there is nothing else: " + Mod.Message);
        }

        private IEnumerator Speed_()
        {
            const int many = 1500;
            Moment_ start = Now_();
            int[] all = new int[many];
            for (int i = 0; i < many; i++) all[i] = Api.Make("Cube", false, City.Land(-200f + i % 50 * 6f, -40f - i / 50 * 6f), Quaternion.identity);
            InstanceID[] ids = Array.ConvertAll(all, new Converter<int, InstanceID>(Id));
            System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
            new Objects.Field(false).Inside(new Box(-300f, 0f, 300f, -300f, 0f), false);
            double inside = clock.Elapsed.TotalMilliseconds;
            Mod.Select(ids);
            clock = System.Diagnostics.Stopwatch.StartNew();
            MoveStep s = new MoveStep(ids);
            double first = clock.Elapsed.TotalMilliseconds;
            yield return Frames(5);
            clock = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 1; i <= 20; i++) s.Want(new Motion(i, 0f, 0f, 0.01f * i), true);
            double each = clock.Elapsed.TotalMilliseconds / 20;
            Mod.Moved(s);
            yield return Done();
            foreach (InstanceID id in ids) Objects.Wide(id);
            clock = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 20; i++) foreach (InstanceID id in ids) { Objects.There(id); Objects.Wide(id); }
            double frames = clock.Elapsed.TotalMilliseconds / 20;
            Note(many + " objects: a rectangle " + inside.ToString("0.0") + " ms, picked up " + first.ToString("0.0") + " ms, each move " + each.ToString("0.0") + " ms, frames around them " + frames.ToString("0.0") + " ms.");
            Check(each < 40 && frames < 15, "many objects are quick enough");
            Mod.Delete(); yield return Done();
            Check(Api.All.Length == start.Objects.Count, "all of them are deleted");
            Mod.Undo(); yield return Done();
            Check(Api.All.Length == start.Objects.Count + many, "and come back");
            Api.Delete(all);
        }

        /// <summary>The other mod is turned off in the middle of it all.</summary>
        private IEnumerator Without()
        {
            Mod.Select(new InstanceID[] { Id(_red), Id(_blue), _all[0] });
            yield return Step(Mod.Selection.All, new Motion(3f, 1f, 4f, 0.2f), false);
            Mod.Delete(); yield return Done();
            CS1ProceduralObjects.Settings settings = Theirs.Current.Settings;
            settings.ForOthers = false;
            yield return Frames(3);
            Check(!Objects.Ready, "the player can turn it off in the other mod");
            Mod.Undo(); yield return Done();
            Check(Things.There(_all[0]), "the rest comes back: " + Mod.Message);
            Mod.Redo(); yield return Done();
            settings.ForOthers = true;
            yield return Frames(3);
            Mod.Undo(); yield return Done();
            Check(Objects.Among(Mod.Selection.All).Count == 2, "and the objects too when it is on again: " + Chosen);
            Theirs.Stop();
            CS1ProceduralObjects.City.Close();
            yield return Frames(3);
            yield return PointAway();
            Mod.Undo(); yield return Done();
            Mod.Redo(); yield return Done();
            Mod.Delete(); yield return Done();
            Mod.Undo(); yield return Done();
            Check(Things.There(_all[0]) && !Objects.Ready, "without the other mod everything else goes on");
            yield return Shoot("10 without again");
        }
    }
}
