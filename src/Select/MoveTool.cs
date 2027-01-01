using System;
using System.Collections.Generic;
using ColossalFramework.Math;
using UnityEngine;

namespace CS1Select
{
    /// <summary>
    /// The tool for selecting and moving. The mouse is followed in every picture. What lies under it is found in the simulation, and that is
    /// also where things are moved.
    /// </summary>
    public class MoveTool : ToolBase
    {
        /// <summary>The class that is used. The small file with Move It's names puts its own here, because other mods look for that.</summary>
        public static Type Sort = typeof(MoveTool);

        /// <summary>The same numbers as in Move It, because other mods ask for them.</summary>
        protected enum State { Rest = 0, Drag = 1, CopyTurns = 2, Box = 3, Copy = 4, Aim = 7 }

        private const float Click = 5f, FirstRepeat = 0.33f, Repeat = 0.033f, Together = 1.5f, Fine = 0.2f, Quick = 0.15f, Sure = 4f;
        private const int MostFrames = 10000;
        /// <summary>A copy in the hand is seen by itself, and each ring takes time.</summary>
        private const int MostInHand = 1500;
        internal static readonly Color Chosen = new Color32(95, 166, 0, 244), Over = new Color32(0, 181, 255, 250), Away = new Color32(255, 160, 47, 191), Joins = new Color32(255, 235, 60, 250), Buried = new Color32(200, 200, 200, 110);

        /// <summary>One button of the mouse.</summary>
        private class Hold { public bool Down, Was, On, Acts; public Vector2 From; public float Since; }

        public Controller Owner;

        private readonly Hold _left = new Hold(), _right = new Hold();
        private State _state = State.Rest;
        private InstanceID _pressed;
        /// <summary>The mouse in the picture before.</summary>
        private Vector2 _was;
        /// <summary>A button that went down while things were on their way in or out, and what it went down on.</summary>
        private bool _early;
        private InstanceID _earlyOn;
        private Vector2 _earlyAt;
        private Vector3 _earlyFrom;
        private Vector3 _ground, _from;
        private float _turn, _swing;
        private MoveStep _step;
        /// <summary>Where the mouse has moved it. Something near can catch it, and then it is in another place.</summary>
        private Motion _hand;
        private Snapper _snapper;
        /// <summary>The road that is bent, when it is alone.</summary>
        private Grab _grab;
        private readonly Speed _speed = new Speed();
        private bool _snaps, _joins;
        private int _frame;

        // Keys
        private float _nextKey, _lastKey;
        private MoveStep _keyStep;

        // The copy in the hand
        private Blueprint _copy;
        private Placing _where;
        private bool _placed;

        // What the player is asked to point at
        private Filter _wants;
        private Action<InstanceID> _got;
        private Blueprint _mirrored;
        private InstanceID _first;

        // Shared with the simulation
        private readonly object _lock = new object();
        private readonly Finder _finder = new Finder();
        /// <summary>For the thread that draws. The other one belongs to the simulation.</summary>
        private readonly Finder _now = new Finder();
        private Ray _ray;
        private float _length;
        private bool _aims, _learned, _wantsLast;
        private Box _box;
        private bool _drawsBox;
        private InstanceID _over;
        private float _overFar;

        // The objects of Procedural Objects. Only the thread that draws can ask for them.
        private InstanceID _object;
        private float _objectFar;
        private Vector3 _lookedAt, _lookedFrom;
        private Quaternion _looked;
        private bool _under;
        private Objects.Field _field;
        private InstanceID[] _objectsInside = new InstanceID[0];

        /// <summary>What lies under the mouse.</summary>
        private InstanceID OverNow { get { InstanceID game = _over; return !_object.IsEmpty && Objects.Wins(_objectFar, game, _overFar) ? _object : game; } }
        private InstanceID[] _inside = new InstanceID[0], _last;
        private string _error;

        protected override void Awake()
        {
            base.Awake();
            // Unity turns a new tool on at once, and that would put away the one the player is using.
            enabled = false;
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            Stop();
            if (Owner != null) Owner.Safely(_speed.End);
            _over = _object = InstanceID.Empty;
        }

        // For the small file with Move It's names

        /// <summary>Called for every change of state, also when it stays the same after a new selection.</summary>
        protected virtual void Told(int state) { }
        /// <summary>Called when something else is selected.</summary>
        public virtual void Selected(InstanceID[] all) { }
        /// <summary>Called for the thing the player presses on.</summary>
        protected virtual void Pressed(InstanceID id) { }

        private void Become(State state) { _state = state; Told((int)state); }

        /// <summary>Ends what the player is in the middle of. What has been moved stays there.</summary>
        public void Stop()
        {
            EndStep();
            lock (_lock) { _drawsBox = _wantsLast = false; _inside = new InstanceID[0]; _last = null; }
            _field = null;
            _objectsInside = new InstanceID[0];
            _left.Acts = _right.Acts = _left.On = _right.On = _early = false;
            _keyStep = null;
            _copy = null;
            _mirrored = null;
            _wants = null;
            _got = null;
            _first = InstanceID.Empty;
            _snapper = null;
            if (_state != State.Rest) Become(State.Rest);
        }

        public bool Carrying { get { return _copy != null; } }

        /// <summary>The next click chooses something to arrange the selected things by.</summary>
        public bool Aiming { get { return _got != null; } }

        /// <param name="kinds">What can be chosen, also when it cannot be selected.</param>
        /// <param name="first">What was chosen before this one, or nothing.</param>
        public void Aim(Kind kinds, InstanceID first, Action<InstanceID> got)
        {
            Stop();
            _wants = new Filter { Wanted = kinds };
            _first = first;
            _got = got;
            Become(State.Aim);
        }

        /// <summary>The next click chooses a road to mirror in. It is shown how it will look.</summary>
        public void AimMirror(Blueprint b, Action<InstanceID> got)
        {
            Aim(Kind.Segments | Kind.Networks, InstanceID.Empty, got);
            _mirrored = b;
        }

        private void Choose()
        {
            if (!Shortcuts.Typing && Ctrl && Shortcuts.Went(KeyCode.Z)) { Stop(); Owner.Refresh(); return; }
            if (_right.Was && !_right.On) { Stop(); Owner.Refresh(); return; }
            // The button can be down from before, and then it does not count.
            if (_left.On && !_left.Was) _placed = true;
            if (_left.On || !_left.Was || !_placed) return;
            _placed = false;
            InstanceID over = Here(Input.mousePosition);
            if (!Aims || over.IsEmpty || !Things.There(over)) return;
            Action<InstanceID> got = _got;
            Stop();
            got(over);
        }

        /// <summary>The line of a road, from one end to the other.</summary>
        public static Mirror LineOf(ushort road)
        {
            NetSegment s = NetManager.instance.m_segments.m_buffer[road];
            Vector3 a = NetManager.instance.m_nodes.m_buffer[s.m_startNode].m_position, b = NetManager.instance.m_nodes.m_buffer[s.m_endNode].m_position;
            return new Mirror(a.x, a.z, b.x, b.z);
        }

        /// <summary>What is mirrored, drawn where it would be made.</summary>
        private void Reflect(RenderManager.CameraInfo camera, bool frames, int most)
        {
            InstanceID over = _over;
            if (_mirrored == null || !Aims || over.Type != InstanceType.NetSegment || !Things.There(over)) return;
            _mirrored.Draw(camera, new Placing { Middle = _mirrored.Middle, Mirror = LineOf(over.NetSegment), Follow = Owner.Settings.FollowLand }, Over, frames, most);
        }

        /// <summary>Puts a copy in the hand. It is made when the player clicks.</summary>
        public void Carry(Blueprint b)
        {
            Stop();
            Vector3 at;
            if (!Ground(out at)) at = b.Middle;
            _copy = b;
            _snapper = new Snapper(b.Spots(), b.Middle, b.Middle, true, 0, Vector3.zero);
            _hand = new Motion(at.x - b.Middle.x, 0f, at.z - b.Middle.z, 0f);
            _where = new Placing { Middle = b.Middle, Follow = Owner.Settings.FollowLand, Motion = _hand };
            _placed = false;
            Become(State.Copy);
        }

        private void Hang(Vector2 mouse)
        {
            Motion m = _hand;
            Vector3 ground;
            // It stays where it is while it is turned.
            if (!_right.Acts && Aims && Ground(out ground)) { _ground = ground; m.X = ground.x - _copy.Middle.x; m.Z = ground.z - _copy.Middle.z; }
            if (_right.On && !_right.Was) { _swing = mouse.x; _turn = m.Angle; }
            if (_right.On && !_right.Acts && Far(_right, mouse)) { _right.Acts = true; _swing = _right.From.x; m.X = _where.Motion.X; m.Z = _where.Motion.Z; Become(State.CopyTurns); }
            if (_right.On && _right.Acts) m.Angle = Swung(mouse);
            _swing = mouse.x;
            if (!Shortcuts.Typing)
            {
                if (Ctrl && (Shortcuts.Went(KeyCode.Z) || Shortcuts.Went(KeyCode.Y))) { Owner.Undo(); return; }
                float size = Alt && Shift ? 1f / 64f : Shift ? 8f : Alt ? 1f / 8f : 1f;
                float turn = Ctrl ? Way(KeyCode.LeftArrow, KeyCode.RightArrow) * size * 0.01534f : 0f, up = Way(KeyCode.PageUp, KeyCode.PageDown) * size * 0.125f, now = Time.realtimeSinceStartup;
                if (turn == 0f && up == 0f) _nextKey = 0f;
                else if (now >= _nextKey) { _nextKey = now + (_nextKey == 0f ? FirstRepeat : Repeat); m.Angle += turn; m.Y += up; }
            }
            // Ctrl turns it with the arrows, so only Alt counts here.
            bool snaps = Owner.Settings.Snap != Alt && !_right.Acts, follow = Owner.Settings.FollowLand;
            // One from a file can be from a map with other heights. When it does not follow the land, it still has to be put on it as a whole.
            _where.Lift = _snapper.Lift = _copy.Loaded && !follow ? Placing.Land(new Vector3(m.X + _copy.Middle.x, 0f, m.Z + _copy.Middle.z)) - _copy.Land.Value : 0f;
            // What is around it changes too, but not in every picture.
            if (Differ(m, _hand) || snaps != _snaps || follow != _where.Follow || ++_frame % 15 == 0) _where.Motion = _snapper.To(m, follow, snaps, Owner.Settings.Join);
            _hand = m;
            _snaps = snaps;
            _where.Follow = follow;
            if (!_right.On && _right.Was)
            {
                if (!_right.Acts) { Stop(); Owner.Refresh(); return; }
                _right.Acts = false;
                Become(State.Copy);
            }
            Blueprint b = _copy;
            // It is also how things are pasted everywhere else.
            if (Aims && !_left.On && !_right.On && !Shortcuts.Typing && Ctrl && !Shift && !Alt && Shortcuts.Went(KeyCode.V)) { Stop(); Owner.Place(b, _where); return; }
            // The button can be down from before, and then it does not count.
            if (_left.On && !_left.Was) _placed = true;
            if (_left.On || !_left.Was || !_placed) return;
            _placed = false;
            if (!Aims) return;
            if (!Shift) Stop();
            Owner.Place(b, _where);
        }

        /// <summary>The angle the right button has turned to.</summary>
        private float Swung(Vector2 mouse)
        {
            _turn += (mouse.x - _swing) / Camera.main.pixelWidth * 1.2f * 2f * Mathf.PI * (Ctrl ? Fine : 1f);
            const float eighth = Mathf.PI / 4f;
            return Alt ? Mathf.Round(_turn / eighth) * eighth : _turn;
        }

        private static bool Held(KeyCode a, KeyCode b) { return Input.GetKey(a) || Input.GetKey(b); }
        private static bool Shift { get { return Held(KeyCode.LeftShift, KeyCode.RightShift); } }
        private static bool Alt { get { return Held(KeyCode.LeftAlt, KeyCode.RightAlt); } }
        private static bool Ctrl { get { return Held(KeyCode.LeftControl, KeyCode.RightControl); } }

        protected override void OnToolGUI(Event e) { }

        protected override void OnToolUpdate()
        {
            Owner.Safely(Follow);
            Owner.Safely(LookForObjects);
            Owner.Safely(delegate { _speed.Tick(_step); });
            string text = null;
            Vector3 at = Vector3.zero;
            if (_copy != null) { if (_where.Motion.Angle != 0f || _where.Motion.Y != 0f) text = Moved(new Motion(0f, _where.Motion.Y, 0f, _where.Motion.Angle)); at = _ground; }
            else if (_step != null) { text = Moved(_grab != null && !_snapper.Caught ? _hand : _step.Motion); at = _ground; }
            else if ((_state == State.Rest || _state == State.Aim) && Aims)
            {
                InstanceID over = OverNow;
                PrefabInfo what = Things.What(over);
                if (Objects.There(over)) { text = Objects.Name(over); at = Things.At(over); }
                else if ((object)what != null) { text = SelectTool.NameOf(what); at = Things.Middle(over); }
            }
            ShowToolInfo(text != null, text, at);
        }

        private bool Aims { get { return !m_toolController.IsInsideUI && Cursor.visible; } }

        private static string Moved(Motion m)
        {
            string text = m.X == 0f && m.Z == 0f ? "" : Mathf.Sqrt(m.X * m.X + m.Z * m.Z).ToString("0.0") + " m";
            if (m.Angle != 0f) text += "   " + (m.Angle * Mathf.Rad2Deg).ToString("0") + "°";
            if (m.Y != 0f) text += "   " + (m.Y > 0f ? "+" : "") + m.Y.ToString("0.00") + " m";
            return text == "" ? "0.0 m" : text.Trim();
        }

        private void Follow()
        {
            string error;
            InstanceID[] last;
            lock (_lock) { error = _error; _error = null; last = _last; _last = null; }
            if (error != null) Mod.Log("Something under the mouse could not be read. " + error);
            if (last != null) EndBox(last);

            Read(_left, 0);
            Read(_right, 1);
            Vector2 mouse = Input.mousePosition;
            if (_copy != null) { Hang(mouse); return; }
            if (_got != null) { Choose(); return; }
            // What is on its way in or out cannot be taken hold of. It is over in a few pictures, and a button that is still down counts then.
            if (!_left.Down) _early = false;
            if (Owner.Busy && _step == null && _state == State.Rest)
            {
                if (!_early && _left.On)
                {
                    // The mouse can be far away when it is over, and the player means what was there at the press.
                    _early = Ground(out _earlyFrom);
                    _earlyAt = mouse;
                    _earlyOn = Here(mouse);
                }
                _left.Down = _left.On = _left.Was = _right.Down = _right.On = _right.Was = false;
            }
            if (_left.On || _right.On || _left.Was)
            {
                Vector3 ground;
                if (Ground(out ground))
                {
                    if (_left.On && !_left.Was) _from = _early ? _earlyFrom : ground;
                    else if (_left.Acts && _state == State.Drag)
                    {
                        // Ctrl and Alt together make the hand steady. They can be pressed and let go in the middle of a drag.
                        float rate = Ctrl && Alt ? Fine : 1f;
                        Motion m = _hand;
                        Move(new Motion(m.X + (ground.x - _ground.x) * rate, m.Y, m.Z + (ground.z - _ground.z) * rate, m.Angle));
                    }
                    _ground = ground;
                }
            }
            Left(mouse);
            Right(mouse);
            if (_step != null && !_left.Acts && !_right.Acts) { EndStep(); Become(State.Rest); }
            if (_state == State.Rest && !Shortcuts.Typing) Keys();
            _was = mouse;
        }

        /// <summary>A button counts from when it is pressed on the map, and until it is let go anywhere.</summary>
        private void Read(Hold hold, int button)
        {
            // In a large city a click can be over between two pictures. Then the button is up again already, and only this still knows of it.
            bool down = Input.GetMouseButton(button) || Input.GetMouseButtonDown(button), fresh = down && !hold.Down;
            hold.Down = down;
            hold.Was = hold.On;
            if (!down) hold.On = false;
            else if (fresh && (Aims || (_early && button == 0))) { hold.On = true; hold.From = Input.mousePosition; hold.Since = Time.realtimeSinceStartup; }
        }

        private bool Far(Hold hold, Vector2 mouse) { return (mouse - hold.From).magnitude > Click * UiKit.ScreenScale; }

        /// <summary>Looks for an object under the mouse, when the mouse or the camera has moved, and now and then for what has moved below it.</summary>
        private void LookForObjects()
        {
            Filter filter = _wants ?? Owner.Settings.Filter;
            if ((_state != State.Rest && _state != State.Aim) || !Aims || !filter.Has(Kind.Objects) || !Objects.Ready) { _object = InstanceID.Empty; return; }
            Transform eye = Camera.main.transform;
            bool under = Underground.Shown;
            if (Input.mousePosition == _lookedAt && eye.position == _lookedFrom && eye.rotation == _looked && under == _under && Time.frameCount % 15 != 0) return;
            _lookedAt = Input.mousePosition; _lookedFrom = eye.position; _looked = eye.rotation;
            _under = under;
            _object = ObjectAt(_lookedAt, out _objectFar);
        }

        private static InstanceID ObjectAt(Vector2 mouse, out float far)
        {
            Ray ray = Camera.main.ScreenPointToRay(mouse);
            Vector3 ground;
            if (!Underground.Shown) return Objects.Under(ray, out far);
            far = 0f;
            return Ground(mouse, out ground) ? Objects.UnderLand(ray, ground, out far) : InstanceID.Empty;
        }

        /// <summary>What goes along when something is taken hold of: the rest of its group, when it is an object.</summary>
        private InstanceID[] With(InstanceID id) { return Objects.Is(id) && !Owner.Parts ? Objects.Group(id) : new InstanceID[] { id }; }

        /// <summary>
        /// What lies under the mouse right now. In a large city the simulation can be many pictures behind, and what it has found is then what the
        /// mouse was at before.
        /// </summary>
        private InstanceID Here(Vector2 mouse)
        {
            try
            {
                Camera camera = Camera.main;
                Ray ray = camera.ScreenPointToRay(mouse);
                Vector3 ground;
                if (!Ground(mouse, out ground)) ground = ray.origin + ray.direction * camera.farClipPlane;
                Filter wants = _wants, filter = wants ?? Owner.Settings.Filter;
                InstanceID game = _now.Under(ray, camera.farClipPlane, ground, filter, Finder.Seen, Owner.Parts || (wants != null && !wants.Has(Kind.Buildings)));
                float far = 0f;
                InstanceID thing = filter.Has(Kind.Objects) ? ObjectAt(mouse, out far) : InstanceID.Empty;
                return !thing.IsEmpty && Objects.Wins(far, game, _now.Far) ? thing : game;
            }
            // The simulation can be changing the same things.
            catch (Exception e) { lock (_lock) _error = e.ToString(); return OverNow; }
        }

        /// <summary>The player means to pull, and has not only clicked with a hand that shakes.</summary>
        private bool Pulls(Vector2 mouse) { return Far(_left, mouse) && (Time.realtimeSinceStartup - _left.Since > Quick || (mouse - _left.From).magnitude > Sure * Click * UiKit.ScreenScale); }

        private void Left(Vector2 mouse)
        {
            if (_left.On && !_left.Was)
            {
                if (_early) _left.From = _earlyAt;
                _pressed = _early && Things.There(_earlyOn) ? _earlyOn : Here(_left.From);
                // A quick hand presses and pulls between two pictures, and is off a narrow road when it is seen.
                if (_pressed.IsEmpty && (mouse - _was).magnitude < 0.1f * Camera.main.pixelHeight) _pressed = Here(_was);
                _early = false;
                _keyStep = null;
                if (!_pressed.IsEmpty) Pressed(_pressed);
                return;
            }
            // It can have been let go already, when the pictures are slow. Then it is still a pull, and not a click.
            if ((_left.On || _left.Was) && !_left.Acts && Pulls(mouse) && _state != State.Box)
            {
                _left.Acts = true;
                bool has = !_pressed.IsEmpty && Things.There(_pressed), chosen = has && Owner.Selection.Has(_pressed);
                // Shift is always a rectangle. So is Alt, which takes away, unless it starts on something that is selected.
                if (_step != null || (has && !Shift && (chosen || !Alt || Ctrl)))
                {
                    // Pulling is enough to pick something up.
                    if (_step == null && !chosen) Owner.Select(With(_pressed));
                    BeginStep();
                    // From where the button went down. A quick hand is already far away.
                    Vector3 now = _ground;
                    _ground = _from;
                    if (!_left.On) { Move(new Motion(_hand.X + now.x - _from.x, _hand.Y, _hand.Z + now.z - _from.z, _hand.Angle)); _ground = now; }
                }
                else if (_state == State.Rest && _left.On)
                {
                    lock (_lock) { _learned = false; _inside = new InstanceID[0]; }
                    _field = Owner.Settings.Filter.Has(Kind.Objects) ? new Objects.Field(Underground.Shown) : null;
                    Become(State.Box);
                }
            }
            if (_state == State.Box && _left.On)
            {
                float turn = Camera.main.transform.eulerAngles.y * Mathf.Deg2Rad;
                lock (_lock) { _box = new Box(_from.x, _from.z, _ground.x, _ground.z, turn); _drawsBox = true; }
                if (_field != null) _objectsInside = _field.Inside(_box, Owner.Parts);
            }
            if (_left.On || !_left.Was) return;
            // It was let go.
            if (_state == State.Box) lock (_lock) _wantsLast = true;
            else if (!_left.Acts) Take(_pressed);
            _left.Acts = false;
        }

        private void Right(Vector2 mouse)
        {
            if (_right.On && !_right.Was) { _swing = mouse.x; _turn = _step == null ? 0f : _step.Motion.Angle; _keyStep = null; return; }
            if (_right.On && !_right.Acts && Far(_right, mouse) && _state != State.Box && Owner.Selection.Count > 0)
            {
                _right.Acts = true;
                _swing = _right.From.x;
                BeginStep();
            }
            if (_right.On && _right.Acts)
            {
                Motion m = _hand;
                Move(new Motion(m.X, m.Y, m.Z, Swung(mouse)));
            }
            _swing = mouse.x;
            if (_right.On || !_right.Was) return;
            if (_state == State.Box) Stop();
            else if (!_right.Acts && _step == null) { if (Owner.Selection.Count > 0) Owner.Select(new InstanceID[0]); else Owner.Use(Mode.None); }
            _right.Acts = false;
        }

        private void BeginStep()
        {
            if (_step != null) return;
            _step = new MoveStep(Owner.Selection.All);
            _hand = new Motion();
            _snapper = null;
            _grab = null;
            _snaps = _joins = false;
            Become(State.Drag);
        }

        private static bool Differ(Motion a, Motion b) { return a.X != b.X || a.Y != b.Y || a.Z != b.Z || a.Angle != b.Angle; }

        /// <summary>Ctrl or Alt turns it around for as long as it is held. Both together make the hand steady.</summary>
        private bool Snaps { get { return Owner.Settings.Snap != (Ctrl != Alt); } }

        /// <summary>The road that is selected, when it is the only thing.</summary>
        private ushort Alone { get { InstanceID[] all = Owner.Selection.All; return all.Length == 1 && all[0].Type == InstanceType.NetSegment ? all[0].NetSegment : (ushort)0; } }

        private void Move(Motion m)
        {
            // Only the left button brings things to another place. Alt has another meaning with the right one.
            bool snaps = _left.Acts && !_right.Acts && Snaps, first = false;
            ushort road = _snapper == null && _left.Acts ? Alone : (ushort)0;
            // A road by itself does not wait for the simulation. In a large city that can take so long that the player has let go again.
            if (_snapper == null && _left.Acts && (road != 0 || _step.Ready))
            {
                first = true;
                Vector3 bend = _step.Middle;
                if (road != 0)
                {
                    NetNode[] nodes = NetManager.instance.m_nodes.m_buffer;
                    NetSegment s = NetManager.instance.m_segments.m_buffer[road];
                    Vector3 a = nodes[s.m_startNode].m_position, d = nodes[s.m_endNode].m_position;
                    bend = Grab.Middle(a, s.m_startDirection, d, s.m_endDirection);
                    _grab = new Grab(a, d, bend, _from);
                }
                _snapper = new Snapper(road != 0 ? new List<Snapper.Spot>() : _step.Spots(), road != 0 ? bend : _step.Middle, _from, false, road, bend);
            }
            if (!first && !Differ(m, _hand) && snaps == _snaps) return;
            _hand = m;
            _snaps = snaps;
            _joins = snaps && Owner.Settings.Join;
            if (_grab != null) m = _grab.To(m);
            Curve curve = null;
            if (_snapper != null) { m = _snapper.To(m, Owner.Settings.FollowLand, snaps, _joins); curve = _snapper.Curve; }
            if (Differ(m, _step.Motion) || curve != null) _step.Want(m, Owner.Settings.FollowLand, curve);
        }

        private void EndStep()
        {
            MoveStep s = _step;
            _step = null;
            _snapper = null;
            _grab = null;
            if (s == null || s.Motion.IsNone) return;
            s.Rest();
            Owner.Moved(s, _joins);
        }

        /// <summary>Alt on a road means the node in its nearest end. In a larger selection Alt takes the road away.</summary>
        private bool MeansNode(InstanceID id) { return Alt && id.Type == InstanceType.NetSegment && (Shift || Owner.Selection.Count < 2 || !Owner.Selection.Has(id)); }

        private InstanceID End(InstanceID road, Vector3 from, bool near)
        {
            NetSegment s = NetManager.instance.m_segments.m_buffer[road.NetSegment];
            NetNode[] nodes = NetManager.instance.m_nodes.m_buffer;
            Vector3 a = nodes[s.m_startNode].m_position - from, b = nodes[s.m_endNode].m_position - from;
            ushort k = a.x * a.x + a.z * a.z <= b.x * b.x + b.z * b.z == near ? s.m_startNode : s.m_endNode, owner = Owner.Parts ? (ushort)0 : NetNode.FindOwnerBuilding(k, 363f);
            // A node of a station stays with it.
            return owner != 0 ? new InstanceID { Building = Things.Whole(owner) } : new InstanceID { NetNode = k };
        }

        /// <summary>A click on something.</summary>
        private void Take(InstanceID id)
        {
            if (id.IsEmpty) return;
            if (!Shift && !Alt) { Owner.Select(With(id)); Become(State.Rest); return; }
            List<InstanceID> all = new List<InstanceID>(Owner.Selection.All);
            if (MeansNode(id))
            {
                InstanceID near = End(id, _from, true), far = End(id, _from, false);
                // The same as in Move It: the nearest one, and the other one the next time. With shift they are added.
                if (Shift) { if (!all.Contains(near)) all.Add(near); else if (!all.Remove(far)) all.Add(far); }
                else { bool other = all.Contains(near) && !all.Contains(far); all.Clear(); all.Add(other ? far : near); }
            }
            else if (all.Contains(id)) { HashSet<InstanceID> group = new HashSet<InstanceID>(With(id)); all.RemoveAll(group.Contains); }
            else if (!Alt) foreach (InstanceID one in With(id)) if (!all.Contains(one)) all.Add(one);
            Owner.Select(all);
            Become(State.Rest);
        }

        private void EndBox(InstanceID[] found)
        {
            Become(State.Rest);
            if (_objectsInside.Length > 0)
            {
                List<InstanceID> both = new List<InstanceID>(found);
                both.AddRange(_objectsInside);
                found = both.ToArray();
            }
            _field = null;
            _objectsInside = new InstanceID[0];
            // An empty rectangle changes nothing. Most of them are a hand that slipped.
            if (found.Length == 0) return;
            HashSet<InstanceID> all = Shift || Alt ? new HashSet<InstanceID>(Owner.Selection.All) : new HashSet<InstanceID>();
            if (Alt) all.ExceptWith(found); else all.UnionWith(found);
            Owner.Select(all);
        }

        // Keys. The same ones as in Move It, and the same steps.

        private void Keys()
        {
            if (Ctrl && Shortcuts.Went(KeyCode.Z)) { _keyStep = null; Owner.Undo(); return; }
            if (Ctrl && Shortcuts.Went(KeyCode.Y)) { _keyStep = null; Owner.Redo(); return; }
            if (Owner.Busy) return;
            // It does not matter what is selected now.
            if (Ctrl && !Shift && !Alt && Shortcuts.Went(KeyCode.V)) { _keyStep = null; Owner.Paste(); return; }
            if (Owner.Selection.Count == 0) return;
            if (Ctrl && Shortcuts.Went(KeyCode.C)) { _keyStep = null; Owner.Copy(); return; }
            if (Shortcuts.Went(KeyCode.Delete) || (Ctrl && Shortcuts.Went(KeyCode.B))) { _keyStep = null; Owner.Delete(); return; }
            float size = Alt && Shift ? 1f / 64f : Shift ? 8f : Alt ? 1f / 8f : 1f, x = 0f, y = 0f, z = 0f, angle = 0f;
            if (Ctrl) angle = Way(KeyCode.LeftArrow, KeyCode.RightArrow) * size * 0.01534f;
            else
            {
                x = Way(KeyCode.RightArrow, KeyCode.LeftArrow) * size * 2f;
                z = Way(KeyCode.UpArrow, KeyCode.DownArrow) * size * 2f;
                y = Way(KeyCode.PageUp, KeyCode.PageDown) * size * 0.125f;
            }
            float now = Time.realtimeSinceStartup;
            if (x == 0f && y == 0f && z == 0f && angle == 0f)
            {
                if (_nextKey > 0f && _keyStep != null) _keyStep.Rest();
                _nextKey = 0f;
                return;
            }
            if (now < _nextKey) return;
            _nextKey = now + (_nextKey == 0f ? FirstRepeat : Repeat);
            // Up on the arrows is away from the player.
            Motion m = new Motion(0f, y, 0f, angle);
            float look = Camera.main.transform.eulerAngles.y * Mathf.Deg2Rad;
            m.X = x * Mathf.Cos(look) + z * Mathf.Sin(look);
            m.Z = z * Mathf.Cos(look) - x * Mathf.Sin(look);
            // Several presses right after each other are one change to take back.
            if (_keyStep == null || now - _lastKey > Together || Colors.Steps.Last != _keyStep)
            {
                _keyStep = new MoveStep(Owner.Selection.All);
                _keyStep.Want(m, Owner.Settings.FollowLand);
                Owner.Moved(_keyStep);
            }
            else { _keyStep.Want(_keyStep.Motion.And(m), Owner.Settings.FollowLand); Owner.Refresh(); }
            _lastKey = now;
        }

        private static float Way(KeyCode more, KeyCode less) { return (Input.GetKey(more) ? 1f : 0f) - (Input.GetKey(less) ? 1f : 0f); }

        // Pointing

        private static bool Ground(out Vector3 at) { return Ground(Input.mousePosition, out at); }

        private static bool Ground(Vector2 mouse, out Vector3 at)
        {
            Camera camera = Camera.main;
            RaycastInput input = new RaycastInput(camera.ScreenPointToRay(mouse), camera.farClipPlane);
            input.m_ignoreTerrain = false;
            RaycastOutput hit;
            bool found = RayCast(input, out hit);
            at = hit.m_hitPos;
            return found;
        }

        protected override void OnToolLateUpdate()
        {
            Camera camera = Camera.main;
            lock (_lock)
            {
                _aims = Aims && (_state == State.Rest || _state == State.Aim);
                _ray = camera.ScreenPointToRay(Input.mousePosition);
                _length = camera.farClipPlane;
            }
            // The maps the player opens are not closed by the tool.
            OverrideInfoMode = false;
        }

        public override void SimulationStep()
        {
            Ray ray;
            float length;
            bool aims, box, last, learned;
            Box area;
            lock (_lock) { ray = _ray; length = _length; aims = _aims; box = _drawsBox; area = _box; last = _wantsLast; learned = _learned; if (box) _learned = true; }
            try
            {
                Filter wants = _wants, filter = wants ?? Owner.Settings.Filter;
                // A track inside a station is as good as any other to mirror in.
                bool parts = Owner.Parts || (wants != null && !wants.Has(Kind.Buildings));
                InstanceID over = InstanceID.Empty;
                if (box)
                {
                    if (!learned) _finder.Learn();
                    InstanceID[] inside = _finder.Inside(area, filter, Finder.Seen, parts).ToArray();
                    lock (_lock)
                    {
                        // It can have been given up in the meantime.
                        if (_drawsBox) _inside = inside;
                        if (last && _wantsLast) { _last = inside; _inside = new InstanceID[0]; _drawsBox = _wantsLast = false; }
                    }
                }
                else if (last) lock (_lock) { _last = new InstanceID[0]; _wantsLast = false; }
                else if (aims)
                {
                    RaycastInput input = new RaycastInput(ray, length);
                    input.m_ignoreTerrain = false;
                    RaycastOutput hit;
                    Vector3 ground = RayCast(input, out hit) ? hit.m_hitPos : ray.origin + ray.direction * length;
                    over = _finder.Under(ray, length, ground, filter, Finder.Seen, parts);
                    _overFar = _finder.Far;
                }
                _over = over;
            }
            catch (Exception e)
            {
                _over = InstanceID.Empty;
                lock (_lock) { if (_wantsLast) { _last = new InstanceID[0]; _wantsLast = _drawsBox = false; } _error = e.ToString(); }
            }
        }

        // Drawing

        public override void RenderOverlay(RenderManager.CameraInfo camera)
        {
            InstanceID[] inside;
            Box box;
            bool draws;
            lock (_lock) { inside = _inside; box = _box; draws = _drawsBox; }
            int left = MostFrames;
            if (Underground.Shown && Owner.Settings.Filter.Has(Kind.Objects)) Owner.Safely(delegate { Objects.DrawBuried(camera, Buried); });
            // The frames are drawn on top of the things, and would hide the color.
            if (!Owner.Coloring) Frames(camera, Owner.Selection.All, Chosen, ref left);
            if (draws)
            {
                Color color = Alt ? Away : Over;
                Frames(camera, inside, color, ref left);
                Frames(camera, _objectsInside, color, ref left);
                Quad3 quad = new Quad3();
                box.Corner(0, out quad.a.x, out quad.a.z); box.Corner(1, out quad.b.x, out quad.b.z);
                box.Corner(2, out quad.c.x, out quad.c.z); box.Corner(3, out quad.d.x, out quad.d.z);
                color.a = 0.4f;
                RenderManager.instance.OverlayEffect.DrawQuad(camera, color, quad, -1f, 1280f, false, true);
            }
            if (_copy != null) Owner.Safely(delegate { _copy.Draw(camera, _where, Over, true, MostInHand); });
            if (_snapper != null && (_step != null || _copy != null)) Owner.Safely(delegate { Catch(camera); });
            if (_mirrored != null) Owner.Safely(delegate { Reflect(camera, true, MostInHand); });
            InstanceID over = OverNow;
            if (_state == State.Aim)
            {
                if (!_first.IsEmpty) Things.Draw(camera, _first, Joins);
                if (Aims && !over.IsEmpty) Things.Draw(camera, over, Joins);
            }
            Vector3 ground;
            if (_state == State.Rest && Aims && MeansNode(over) && Things.There(over) && Ground(out ground)) Things.Draw(camera, End(over, ground, true), Over);
            else if (_state == State.Rest && Aims && !over.IsEmpty) Things.Draw(camera, over, Owner.Selection.Has(over) && Alt ? Away : Over);
        }

        /// <summary>The line it lies on, and the nodes that will become one.</summary>
        private void Catch(RenderManager.CameraInfo camera)
        {
            if (_snapper.Guide.HasValue) RenderManager.instance.OverlayEffect.DrawBezier(camera, Joins, _snapper.Guide.Value, 1.5f, 100000f, -100000f, -1f, 1280f, false, true);
            NetNode[] nodes = NetManager.instance.m_nodes.m_buffer;
            foreach (ushort k in _snapper.Joins)
                if (Joints.There(k)) RenderManager.instance.OverlayEffect.DrawCircle(camera, Joins, nodes[k].m_position, Mathf.Max(8f, nodes[k].Info.m_halfWidth * 2f + 3f), -1f, 1280f, false, true);
        }

        /// <summary>The things themselves, where they would stand.</summary>
        public override void RenderGeometry(RenderManager.CameraInfo camera)
        {
            base.RenderGeometry(camera);
            if (_copy != null) Owner.Safely(delegate { _copy.Draw(camera, _where, Over, false, MostFrames); });
            if (_mirrored != null) Owner.Safely(delegate { Reflect(camera, false, MostFrames); });
        }

        /// <summary>Only what the camera sees, and no more than anybody can tell apart. Move It draws all of them, wherever they are.</summary>
        private static void Frames(RenderManager.CameraInfo camera, InstanceID[] all, Color color, ref int left)
        {
            for (int i = 0; i < all.Length && left > 0; i++)
            {
                PrefabInfo what = Things.What(all[i]);
                if (((object)what == null && !Objects.There(all[i])) || !camera.Intersect(Things.Middle(all[i]), Things.Reach(all[i], what) + 8f)) continue;
                Things.Draw(camera, all[i], color);
                left--;
            }
        }
    }
}
