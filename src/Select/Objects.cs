using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using ColossalFramework.Math;
using UnityEngine;

namespace CS1Select
{
    /// <summary>
    /// The objects of the mod Procedural Objects. The game does not know them, so they are asked for in that mod, by the names it promises to keep.
    /// Without it, or while it is off, there simply are none. Here they have the number of a lane, which nothing else that can be selected has, and
    /// that is how mods have always told each other about them. All of it is for the thread that draws. In the simulation there are none.
    /// </summary>
    public static class Objects
    {
        public const string ApiName = "CS1ProceduralObjects.Api";
        /// <summary>In seconds.</summary>
        private const float LookEach = 3f;
        /// <summary>The highest number there is room for.</summary>
        private const int Highest = 0xFFFFFE;
        /// <summary>In metres. A sign on a wall is in front of it, although the game takes the wall for thicker than it is.</summary>
        private const float InFront = 1.5f, Below = 1f;

        private delegate int Finds(Ray line, out float distance);

#pragma warning disable 0649 // They are filled in by name.
        /// <summary>The names in the other mod.</summary>
        private class Link
        {
            public Func<bool> IsReady;
            public Func<int[]> All;
            public Func<int, bool> Exists, IsBuilding;
            public Finds Find;
            public Func<int, int[]> GetGroup;
            public Func<int, string> GetAsset;
            public Func<int, Vector3> GetPosition, GetSize;
            public Func<int, Quaternion> GetRotation;
            public Action<int[], Vector3[], Quaternion[]> Place;
            public Func<int[], object> Keep;
            public Func<object, int[]> Restore;
            public Func<int[], Vector3, int[]> Copy;
            public Action<int[]> Delete;

            public Link(Type api)
            {
                foreach (FieldInfo f in typeof(Link).GetFields())
                {
                    MethodInfo m = Array.Find(api.GetMethods(BindingFlags.Public | BindingFlags.Static), delegate(MethodInfo x) { return x.Name == f.Name || x.Name == "get_" + f.Name; });
                    if (m == null) throw new MissingMethodException(ApiName, f.Name);
                    f.SetValue(this, Delegate.CreateDelegate(f.FieldType, m));
                }
            }
        }

#pragma warning restore 0649
        private static Link _link;
        private static int _thread;
        private static float _next;
        private static bool _told;

        /// <summary>When a city opens and closes.</summary>
        public static void Begin() { _link = null; _next = 0f; _told = false; _thread = Thread.CurrentThread.ManagedThreadId; }
        public static void Forget() { _link = null; Sizes.Clear(); _buriedUntil = 0f; }

        /// <summary>
        /// In every frame. The other mod can start later than this one, and be turned on or built again while the city is open. Then an old copy of it
        /// is still there, but that one is never ready.
        /// </summary>
        public static void Tick()
        {
            if (Ready || Time.realtimeSinceStartup < _next) return;
            _next = Time.realtimeSinceStartup + LookEach;
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type api = a.GetType(ApiName, false);
                if (api == null) continue;
                try
                {
                    Link l = new Link(api);
                    if (!l.IsReady()) continue;
                    _link = l;
                    if (!_told) Mod.Log("The objects of Procedural Objects can be selected.");
                    _told = true;
                    return;
                }
                catch (Exception e) { if (!_told) Mod.Log("The objects of Procedural Objects cannot be selected. " + e.Message); _told = true; }
            }
        }

        /// <summary>They can be seen and changed now.</summary>
        public static bool Ready { get { Link l = _link; return l != null && Thread.CurrentThread.ManagedThreadId == _thread && l.IsReady(); } }

        // Numbers

        public static bool Is(InstanceID id) { return id.Type == InstanceType.NetLane; }
        private static int Number(InstanceID id) { return (int)id.NetLane - 1; }
        private static InstanceID Id(int number) { return new InstanceID { NetLane = (uint)number + 1 }; }
        private static bool Fits(int number) { return number >= 0 && number < Highest; }

        public static List<InstanceID> Among(ICollection<InstanceID> ids) { return new List<InstanceID>(ids).FindAll(Is); }

        // One of them

        public static bool There(InstanceID id) { return Is(id) && Ready && _link.Exists(Number(id)); }
        public static Vector3 At(InstanceID id) { return There(id) ? _link.GetPosition(Number(id)) : Vector3.zero; }

        /// <summary>The way it faces, counted as for the houses of the game.</summary>
        public static float Angle(InstanceID id) { return There(id) ? Angle(_link.GetRotation(Number(id))) : 0f; }
        private static float Angle(Quaternion turn) { return -turn.eulerAngles.y * Mathf.Deg2Rad; }

        /// <summary>The same, turned some more around a line straight up.</summary>
        private static Quaternion Turned(Quaternion turn, float angle) { return Quaternion.AngleAxis(angle * Mathf.Rad2Deg, Vector3.down) * turn; }

        public static string Name(InstanceID id) { return There(id) ? SelectTool.Plain(_link.GetAsset(Number(id))) : ""; }

        /// <summary>How wide it is seen from above, however it is turned.</summary>
        public static float Wide(InstanceID id) { return There(id) ? Wide(Size(Number(id)), _link.GetRotation(Number(id))) : 0f; }

        private struct Sized { public Vector3 Size; public float Until; }
        private static readonly Dictionary<int, Sized> Sizes = new Dictionary<int, Sized>();
        /// <summary>In seconds.</summary>
        private const float KeepSize = 2f;
        private const int MeasureAtOnce = 10;
        private static int _measured, _frame;

        /// <summary>
        /// The other mod goes through the whole shape to answer, and all that is selected is asked about in every frame. So it is remembered, and only
        /// a few are asked about again in each frame.
        /// </summary>
        private static Vector3 Size(int number)
        {
            if (_frame != Time.frameCount) { _frame = Time.frameCount; _measured = 0; }
            Sized s;
            if (Sizes.TryGetValue(number, out s) && (Time.realtimeSinceStartup < s.Until || _measured++ >= MeasureAtOnce)) return s.Size;
            Sizes[number] = s = new Sized { Size = _link.GetSize(number), Until = Time.realtimeSinceStartup + KeepSize };
            return s.Size;
        }

        private static float Wide(Vector3 size, Quaternion turn)
        {
            Vector3 a = turn * new Vector3(size.x, 0f, 0f), b = turn * new Vector3(0f, size.y, 0f), c = turn * new Vector3(0f, 0f, size.z);
            return Mathf.Max(2f, Mathf.Abs(a.x) + Mathf.Abs(b.x) + Mathf.Abs(c.x), Mathf.Abs(a.z) + Mathf.Abs(b.z) + Mathf.Abs(c.z));
        }

        /// <summary>A ring, as the game has it around a prop.</summary>
        public static void Draw(RenderManager.CameraInfo camera, InstanceID id, Color color) { if (There(id)) Ring(camera, At(id), Wide(id), color); }

        private static void Ring(RenderManager.CameraInfo camera, Vector3 at, float wide, Color color) { RenderManager.instance.OverlayEffect.DrawCircle(camera, color, at, wide, at.y - 100f, at.y + 100f, false, true); }

        /// <summary>The land it covers. For a plain shape, which has nothing else to show how it is turned.</summary>
        private static void Floor(RenderManager.CameraInfo camera, Vector3 at, Vector3 size, Quaternion turn, Color color)
        {
            Vector3[] sides = { turn * Vector3.right * Mathf.Max(0.5f, size.x) / 2f, turn * Vector3.up * Mathf.Max(0.5f, size.y) / 2f, turn * Vector3.forward * Mathf.Max(0.5f, size.z) / 2f };
            // Without the side that goes up the most.
            Array.Sort(sides, delegate(Vector3 x, Vector3 y) { return Mathf.Abs(x.normalized.y).CompareTo(Mathf.Abs(y.normalized.y)); });
            Vector3 a = sides[0], b = sides[1];
            color.a = 0.6f;
            RenderManager.instance.OverlayEffect.DrawQuad(camera, color, new Quad3(at - a - b, at + a - b, at + a + b, at - a + b), at.y - 100f, at.y + 100f, false, true);
        }

        // Finding them

        /// <summary>The nearest one on a line that is not below the land.</summary>
        public static InstanceID Under(Ray ray, out float far)
        {
            far = float.MaxValue;
            if (!Ready) return InstanceID.Empty;
            int n = _link.Find(ray, out far);
            if (!Fits(n)) return InstanceID.Empty;
            Vector3 hit = ray.origin + ray.direction.normalized * far;
            return hit.y < TerrainManager.instance.SampleDetailHeight(hit) - Below ? InstanceID.Empty : Id(n);
        }

        /// <summary>It lies below the land, and can only be seen by its ring.</summary>
        private static bool IsBuried(Vector3 at) { return at.y < TerrainManager.instance.SampleDetailHeight(at) - Below; }

        private const float LookForBuriedEach = 0.5f;
        private const int MostRings = 300;
        private static InstanceID[] _buried = new InstanceID[0];
        private static float _buriedUntil;

        /// <summary>All that lie below the land. In a large city there are many to go through, so they are remembered for a moment.</summary>
        private static InstanceID[] Buried()
        {
            if (!Ready) return new InstanceID[0];
            if (Time.realtimeSinceStartup < _buriedUntil) return _buried;
            List<InstanceID> all = new List<InstanceID>();
            foreach (int n in _link.All()) if (Fits(n) && IsBuried(_link.GetPosition(n))) all.Add(Id(n));
            _buriedUntil = Time.realtimeSinceStartup + LookForBuriedEach;
            return _buried = all.ToArray();
        }

        /// <summary>A ring for each of them, because the land covers them in every view of the game.</summary>
        public static void DrawBuried(RenderManager.CameraInfo camera, Color color)
        {
            int n = 0;
            foreach (InstanceID id in Buried())
            {
                if (n >= MostRings) return;
                if (!There(id) || !camera.Intersect(At(id), Wide(id) + 8f)) continue;
                Draw(camera, id, color);
                n++;
            }
        }

        /// <summary>The one below the land that the player points at: by its ring, the smallest if there are several, or by itself.</summary>
        /// <param name="ground">Where the line meets the land.</param>
        public static InstanceID UnderLand(Ray ray, Vector3 ground, out float far)
        {
            far = 0f;
            InstanceID found = InstanceID.Empty;
            float least = float.MaxValue;
            foreach (InstanceID id in Buried())
            {
                if (!There(id)) continue;
                Vector3 at = At(id);
                float x = at.x - ground.x, z = at.z - ground.z;
                // Most are far away, and their size takes time to ask for.
                if (x * x + z * z > 200f * 200f) continue;
                float wide = Wide(id);
                if (x * x + z * z > wide * wide / 4f || wide >= least) continue;
                least = wide;
                found = id;
            }
            if (!found.IsEmpty || !Ready) return found;
            int n = _link.Find(new Ray(ground, ray.direction), out far);
            far += Vector3.Distance(ray.origin, ground);
            return Fits(n) && IsBuried(_link.GetPosition(n)) ? Id(n) : InstanceID.Empty;
        }

        /// <summary>Whether the player means the object, and not the game's own thing on the same line.</summary>
        public static bool Wins(float far, InstanceID other, float otherFar)
        {
            bool thick = other.Type == InstanceType.Building || other.Type == InstanceType.NetSegment || other.Type == InstanceType.NetNode;
            return other.IsEmpty || far < otherFar + (thick ? InFront : 0f);
        }

        /// <summary>Everything that is in the same group. Alone it is when it is in none.</summary>
        public static InstanceID[] Group(InstanceID id)
        {
            if (!There(id)) return new InstanceID[] { id };
            return Array.ConvertAll(_link.GetGroup(Number(id)), new Converter<int, InstanceID>(Id));
        }

        /// <summary>All the places, remembered while the player draws a rectangle.</summary>
        public class Field
        {
            private readonly List<KeyValuePair<InstanceID, Vector3>> _all = new List<KeyValuePair<InstanceID, Vector3>>();
            private readonly Dictionary<InstanceID, InstanceID[]> _groups = new Dictionary<InstanceID, InstanceID[]>();

            /// <param name="buried">Only those below the land.</param>
            public Field(bool buried)
            {
                if (!Ready) return;
                foreach (int n in _link.All()) if (Fits(n) && (!buried || IsBuried(_link.GetPosition(n)))) _all.Add(new KeyValuePair<InstanceID, Vector3>(Id(n), _link.GetPosition(n)));
            }

            /// <param name="parts">Without the rest of their groups.</param>
            public InstanceID[] Inside(Box box, bool parts)
            {
                HashSet<InstanceID> found = new HashSet<InstanceID>();
                foreach (KeyValuePair<InstanceID, Vector3> o in _all)
                {
                    if (!box.Has(o.Value.x, o.Value.z) || found.Contains(o.Key)) continue;
                    if (parts) { found.Add(o.Key); continue; }
                    InstanceID[] group;
                    // To find a group takes time, so it is only done once for each.
                    if (!_groups.TryGetValue(o.Key, out group)) { group = Group(o.Key); foreach (InstanceID id in group) _groups[id] = group; }
                    found.UnionWith(group);
                }
                InstanceID[] all = new InstanceID[found.Count];
                found.CopyTo(all);
                return all;
            }
        }

        // Moving

        /// <summary>Some of them as they were before a move.</summary>
        public class Moved
        {
            private readonly InstanceID[] _ids;
            private readonly string[] _assets;
            private readonly Vector3[] _at;
            private readonly Quaternion[] _turns;
            private readonly float[] _land;
            /// <summary>They have been turned. If not, their turn is left alone, to the last digit.</summary>
            private bool _turned;
            /// <summary>When things are arranged, each has a way of its own to go.</summary>
            private Motion[] _own;

            /// <returns>Null when there are none among them.</returns>
            public static Moved Of(ICollection<InstanceID> ids)
            {
                List<InstanceID> all = Among(ids).FindAll(Objects.There);
                return all.Count == 0 ? null : new Moved(all.ToArray());
            }

            private Moved(InstanceID[] ids)
            {
                _ids = ids;
                _assets = Array.ConvertAll(ids, delegate(InstanceID id) { return _link.GetAsset(Number(id)); });
                _at = Array.ConvertAll(ids, delegate(InstanceID id) { return _link.GetPosition(Number(id)); });
                _turns = Array.ConvertAll(ids, delegate(InstanceID id) { return _link.GetRotation(Number(id)); });
                _land = Array.ConvertAll(_at, delegate(Vector3 at) { return Placing.Land(at); });
            }

            // These two are asked for by the simulation, about how it was at the start.

            public void Around(ref Vector3 min, ref Vector3 max) { foreach (Vector3 at in _at) { min = Vector3.Min(min, at); max = Vector3.Max(max, at); } }

            public List<Placed> Places()
            {
                List<Placed> all = new List<Placed>();
                for (int i = 0; i < _ids.Length; i++)
                    all.Add(new Placed { Id = _ids[i].RawData, X = _at[i].x, Y = _at[i].y, Z = _at[i].z, Angle = Objects.Angle(_turns[i]), Turns = true, Lifted = Mathf.Abs(_at[i].y - TerrainManager.instance.SampleDetailHeight(_at[i])) > 0.01f, Land = TerrainManager.instance.SampleDetailHeight(_at[i]) });
                return all;
            }

            /// <param name="places">From <see cref="Places"/>, with the way each has to go.</param>
            public void Arrange(List<Placed> places) { _own = places.ConvertAll<Motion>(delegate(Placed p) { return p.By; }).ToArray(); }

            public void Swap(Dictionary<uint, uint> now)
            {
                uint to;
                for (int i = 0; i < _ids.Length; i++) if (now.TryGetValue(_ids[i].RawData, out to)) _ids[i] = new InstanceID { RawData = to };
            }

            /// <param name="back">To where they were.</param>
            /// <param name="each">Each goes its own way.</param>
            public void Put(Motion m, bool follow, Vector3 middle, bool back, bool each)
            {
                if (!Ready) return;
                List<int> numbers = new List<int>();
                List<Vector3> places = new List<Vector3>();
                List<Quaternion> turns = new List<Quaternion>();
                for (int i = 0; i < _ids.Length; i++)
                {
                    // Another one can have got the number.
                    if (!Objects.There(_ids[i]) || _link.GetAsset(Number(_ids[i])) != _assets[i]) continue;
                    Motion by = back ? new Motion() : each ? _own[i] : m;
                    Vector3 at = _at[i];
                    if (!by.IsNone)
                    {
                        by.Take(each ? at.x : middle.x, each ? at.z : middle.z, ref at.x, ref at.z);
                        at.y += by.Y;
                        if (follow) at.y += Placing.Land(at) - _land[i];
                    }
                    if (by.Angle != 0f) _turned = true;
                    numbers.Add(Number(_ids[i]));
                    places.Add(at);
                    turns.Add(by.Angle == 0f ? _turns[i] : Turned(_turns[i], by.Angle));
                }
                if (numbers.Count > 0) _link.Place(numbers.ToArray(), places.ToArray(), _turned ? turns.ToArray() : null);
            }
        }

        // Copying

        /// <summary>Some of them that a copy is made of.</summary>
        public class Copied
        {
            private class One { public InstanceID Id; public string Asset; public Vector3 At, Size; public Quaternion Turn; public float Land; public PrefabInfo What; }

            private readonly List<One> _all = new List<One>();

            public int Count { get { return _all.Count; } }

            public Copied(ICollection<InstanceID> ids)
            {
                foreach (InstanceID id in Among(ids))
                {
                    if (!Objects.There(id)) continue;
                    int n = Number(id);
                    One o = new One { Id = id, Asset = _link.GetAsset(n), At = _link.GetPosition(n), Size = _link.GetSize(n), Turn = _link.GetRotation(n) };
                    o.Land = Placing.Land(o.At);
                    o.What = _link.IsBuilding(n) ? (PrefabInfo)Loaded<BuildingInfo>(o.Asset) : Loaded<PropInfo>(o.Asset);
                    _all.Add(o);
                }
            }

            /// <summary>Not all of them are made from something in the game, and the game writes in its log when it is asked for what it does not have.</summary>
            private static T Loaded<T>(string name) where T : PrefabInfo { return PrefabCollection<T>.LoadedExists(name) ? PrefabCollection<T>.FindLoaded(name) : null; }

            public void Around(ref Vector3 min, ref Vector3 max) { foreach (One o in _all) { min = Vector3.Min(min, o.At); max = Vector3.Max(max, o.At); } }

            /// <summary>A house cannot be turned inside out in a mirror, and neither can these.</summary>
            private static Quaternion Turn(One o, Placing p) { float was = Objects.Angle(o.Turn); return Turned(o.Turn, p.Turned(was) - was); }

            /// <param name="failed">How many could not be made, because the first one is gone.</param>
            public InstanceID[] Make(Placing p, out int failed)
            {
                List<One> here = _all.FindAll(delegate(One o) { return Objects.There(o.Id) && _link.GetAsset(Number(o.Id)) == o.Asset; });
                failed = _all.Count - here.Count;
                if (here.Count == 0) return new InstanceID[0];
                int[] made = _link.Copy(here.ConvertAll<int>(delegate(One o) { return Number(o.Id); }).ToArray(), Vector3.zero);
                try
                {
                    bool turns = p.Mirror.HasValue || p.Motion.Angle != 0f;
                    _link.Place(made, here.ConvertAll<Vector3>(delegate(One o) { return p.Place(o.At, o.Land); }).ToArray(), turns ? here.ConvertAll<Quaternion>(delegate(One o) { return Turn(o, p); }).ToArray() : null);
                }
                // Otherwise they would lie inside the first ones, where nobody can see them.
                catch (Exception) { _link.Delete(made); throw; }
                return Array.ConvertAll(made, new Converter<int, InstanceID>(Id));
            }

            private static MaterialPropertyBlock _block;

            /// <summary>
            /// Draws them where they would be. How the player has made them only the other mod knows, so it is the asset they are made from, in their
            /// size and turned as they are.
            /// </summary>
            public void Draw(RenderManager.CameraInfo camera, Placing p, Color color, bool frames, ref int n, int most)
            {
                foreach (One o in _all)
                {
                    Vector3 to = p.Place(o.At, o.Land);
                    float wide = Wide(o.Size, o.Turn);
                    if (n >= most || !camera.Intersect(to, wide + 8f)) continue;
                    n++;
                    PropInfo prop = o.What as PropInfo;
                    BuildingInfo house = o.What as BuildingInfo;
                    Mesh mesh = (object)prop != null ? prop.m_mesh : (object)house != null ? house.m_mesh : null;
                    Material look = (object)prop != null ? prop.m_material : (object)house != null ? house.m_material : null;
                    bool drawn = mesh != null && look != null;
                    if (frames) { if (drawn) Ring(camera, to, wide, color); else Floor(camera, to, o.Size, Turn(o, p), color); continue; }
                    if (!drawn) continue;
                    Vector3 size = mesh.bounds.size, scale = Vector3.one;
                    for (int i = 0; i < 3; i++) if (size[i] > 0.01f && o.Size[i] > 0f) scale[i] = o.Size[i] / size[i];
                    if (_block == null) _block = new MaterialPropertyBlock();
                    _block.Clear();
                    _block.SetColor("_Color", (object)prop != null ? prop.m_color0 : house.m_color0);
                    _block.SetVector("_ObjectIndex", RenderManager.DefaultColorLocation);
                    Graphics.DrawMesh(mesh, Matrix4x4.TRS(to, Turn(o, p), scale), look, o.What.m_prefabDataLayer, null, 0, _block);
                }
            }
        }

        // Deleting

        /// <summary>Some of them that have left the city.</summary>
        public class Gone
        {
            private readonly object _kept;
            /// <summary>What the history knows them by while they are away.</summary>
            private readonly InstanceID[] _ids;

            /// <summary>Takes them out of the city.</summary>
            /// <returns>Null when there are none among them.</returns>
            public static Gone Take(ICollection<InstanceID> ids)
            {
                List<InstanceID> all = Among(ids).FindAll(Objects.There);
                return all.Count == 0 ? null : new Gone(all);
            }

            private Gone(List<InstanceID> all)
            {
                int[] numbers = all.ConvertAll<int>(Number).ToArray();
                _kept = _link.Keep(numbers);
                _link.Delete(numbers);
                _ids = all.ConvertAll<InstanceID>(delegate(InstanceID id) { return Blueprint.Outside(); }).ToArray();
                Tell(all.ToArray(), _ids);
            }

            /// <summary>Puts them back exactly as they were. Some can have another number now.</summary>
            public void Bring()
            {
                if (!Ready) throw new InvalidOperationException("Procedural Objects is not there to bring its objects back.");
                Tell(_ids, Array.ConvertAll(_link.Restore(_kept), new Converter<int, InstanceID>(Id)));
            }

            private static void Tell(InstanceID[] was, InstanceID[] now)
            {
                Dictionary<uint, uint> map = new Dictionary<uint, uint>();
                for (int i = 0; i < was.Length; i++) map[was[i].RawData] = now[i].RawData;
                Colors.Steps.Swap(map);
            }
        }
    }
}
