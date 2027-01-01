using System;
using UnityEngine;

namespace CS1Select
{
    /// <summary>
    /// The tool that points at things in the city. What the mouse points at is found in the simulation, in the same way as for the game's own
    /// tools. A click tells the mod, and it decides what happens.
    /// </summary>
    public class SelectTool : ToolBase
    {
        /// <summary>True finds only props.</summary>
        public bool PropsOnly;
        /// <summary>True goes on with each new prop while the button is held.</summary>
        public bool Strokes;
        /// <summary>Called for a click, and with Strokes also for each new prop while the button is held.</summary>
        public Action<InstanceID> Picked;
        /// <summary>Called for a click where there is nothing.</summary>
        public Action Missed;
        /// <summary>Called when the button is let go.</summary>
        public Action LetGo;
        /// <summary>Called for a right click.</summary>
        public Action Stopped;

        /// <summary>The game has no title for most things from the Workshop. Their own names are like "123.Bench_Data".</summary>
        public static string NameOf(PrefabInfo what)
        {
            string name = what.name, title = what.GetUncheckedLocalizedTitle();
            if (name.IndexOf('.') < 0 && !name.EndsWith("_Data")) return title;
            return Plain(name);
        }

        /// <summary>The name of an asset without what the Workshop has added.</summary>
        public static string Plain(string name) { return name.Substring(name.IndexOf('.') + 1).Replace("_Data", ""); }

        /// <summary>The prop under the mouse, or 0.</summary>
        public ushort Pointed { get { InstanceID over = _over; return isActiveAndEnabled && !m_toolController.IsInsideUI && Cursor.visible && over.Type == InstanceType.Prop && Hand.What(over) != null ? over.Prop : (ushort)0; } }
        /// <summary>False when what the mouse points at shows the color itself. A frame would lie on top of it.</summary>
        public bool Framed = true;

        private readonly object _lock = new object();
        private Ray _ray;
        private float _length;
        private bool _aims, _held, _hasProps;
        private InstanceID _over, _last;

        protected override void Awake()
        {
            base.Awake();
            _hasProps = Things.HasProps;
            // Unity turns a new tool on at once, and that would put away the one the player is using.
            enabled = false;
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            _over = InstanceID.Empty;
            Drop();
        }

        private void Drop()
        {
            if (!_held) return;
            _held = false;
            if (LetGo != null) LetGo();
        }

        protected override void OnToolGUI(Event e)
        {
            if (e.type == EventType.MouseUp && e.button == 0) { Drop(); return; }
            if (e.type != EventType.MouseDown || m_toolController.IsInsideUI) return;
            if (e.button == 1) { Drop(); Stopped(); }
            else if (e.button == 0) { _held = true; _last = InstanceID.Empty; if (_over.IsEmpty && PropsOnly) Missed(); else Point(); }
        }

        private void Point()
        {
            InstanceID over = _over;
            if (over.IsEmpty || over == _last) return;
            _last = over;
            Picked(over);
        }

        protected override void OnToolUpdate()
        {
            // The button can be let go outside the window.
            if (_held && !Input.GetMouseButton(0)) Drop();
            if (_held && Strokes && !m_toolController.IsInsideUI) Point();
            InstanceID id = _over;
            Vector3 at;
            PrefabInfo what = m_toolController.IsInsideUI || !Cursor.visible ? null : Hand.What(id);
            if (what == null || !Where(id, out at)) { ShowToolInfo(false, null, Vector3.zero); return; }
            ShowToolInfo(true, NameOf(what), at);
        }

        protected override void OnToolLateUpdate()
        {
            Camera camera = Camera.main;
            lock (_lock)
            {
                _aims = !m_toolController.IsInsideUI && Cursor.visible;
                _ray = camera.ScreenPointToRay(Input.mousePosition);
                _length = camera.farClipPlane;
            }
            OverrideInfoMode = false;
        }

        public override void SimulationStep()
        {
            Ray ray;
            float length;
            bool aims;
            lock (_lock) { ray = _ray; length = _length; aims = _aims; }
            _over = aims ? Find(ray, length, PropsOnly) : InstanceID.Empty;
        }

        private InstanceID Find(Ray ray, float length, bool propsOnly)
        {
            RaycastInput input = new RaycastInput(ray, length);
            if (_hasProps) input.m_ignorePropFlags = PropInstance.Flags.None;
            if (!propsOnly)
            {
                input.m_ignoreBuildingFlags = Building.Flags.None;
                input.m_ignoreTreeFlags = TreeInstance.Flags.None;
                input.m_ignoreSegmentFlags = NetSegment.Flags.None;
            }
            InstanceID found = new InstanceID();
            RaycastOutput hit;
            if (!RayCast(input, out hit)) return found;
            if (hit.m_propInstance != 0) found.Prop = hit.m_propInstance;
            else if (hit.m_treeInstance != 0) found.Tree = hit.m_treeInstance;
            else if (hit.m_building != 0) found.Building = hit.m_building;
            else if (hit.m_netSegment != 0) found.NetSegment = hit.m_netSegment;
            return found;
        }

        private static bool Where(InstanceID id, out Vector3 at)
        {
            at = Vector3.zero;
            switch (id.Type)
            {
                case InstanceType.Prop: at = PropManager.instance.m_props.m_buffer[id.Prop].Position; return true;
                case InstanceType.Tree: at = TreeManager.instance.m_trees.m_buffer[id.Tree].Position; return true;
                case InstanceType.Building: at = BuildingManager.instance.m_buildings.m_buffer[id.Building].m_position; return true;
                case InstanceType.NetSegment: at = NetManager.instance.m_segments.m_buffer[id.NetSegment].m_middlePosition; return true;
                default: return false;
            }
        }

        public override void RenderOverlay(RenderManager.CameraInfo camera)
        {
            Controller owner = Controller.Current;
            // What the sliders change now.
            if (PropsOnly && owner != null && !owner.Coloring)
                foreach (uint prop in owner.Painted.ToArray()) Things.Draw(camera, new InstanceID { Prop = (ushort)prop }, MoveTool.Chosen);
            InstanceID over = _over;
            // It can have left the city since the last step.
            if (!Framed || m_toolController.IsInsideUI || !Cursor.visible || Hand.What(over) == null) return;
            Things.Draw(camera, over, GetToolColor(false, false));
        }
    }
}
