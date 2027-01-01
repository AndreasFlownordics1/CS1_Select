// The names other mods look for in Move It. Everything behind them is in CS1_Select. MOVEIT.md says who uses what.
// The names and types are Move It's own (MIT, Quboid and SamsamTS).
using System;
using System.Collections.Generic;
using System.Reflection;
using CS1Select;
using UnityEngine;

[assembly: AssemblyTitle("CS1_Select, the names of Move It")]
[assembly: AssemblyVersion("3.0.0.0")]

namespace MoveIt
{
    /// <summary>Something that is selected. Two of them are the same when they stand for the same thing.</summary>
    public abstract class Instance
    {
        protected Instance(InstanceID id) { this.id = id; }
        public InstanceID id { get; set; }
        public override bool Equals(object other) { Instance i = other as Instance; return !ReferenceEquals(i, null) && i.id == id; }
        public override int GetHashCode() { return id.GetHashCode(); }

        public static Instance Of(InstanceID id)
        {
            switch (id.Type)
            {
                case InstanceType.Building: return new MoveableBuilding(id);
                case InstanceType.NetNode: return new MoveableNode(id);
                case InstanceType.NetSegment: return new MoveableSegment(id);
                case InstanceType.Prop: return new MoveableProp(id);
                case InstanceType.Tree: return new MoveableTree(id);
                default: return null;
            }
        }
    }

    public class MoveableBuilding : Instance { public MoveableBuilding(InstanceID id) : base(id) { } }
    public class MoveableNode : Instance { public MoveableNode(InstanceID id) : base(id) { } }
    public class MoveableSegment : Instance { public MoveableSegment(InstanceID id) : base(id) { } }
    public class MoveableProp : Instance { public MoveableProp(InstanceID id) : base(id) { } }
    public class MoveableTree : Instance { public MoveableTree(InstanceID id) : base(id) { } }

    public abstract class Action
    {
        /// <summary>A copy of what is selected. A new one is made each time, so nobody has it changed in their hands.</summary>
        public static HashSet<Instance> selection = new HashSet<Instance>();

        public static Bounds GetTotalBounds(bool ignoreSegments, bool excludeNetworks)
        {
            Bounds all = new Bounds();
            bool any = false;
            foreach (Instance i in selection)
            {
                bool net = i is MoveableNode || i is MoveableSegment;
                PrefabInfo what = Things.What(i.id);
                if ((object)what == null || (net && excludeNetworks) || (i is MoveableSegment && ignoreSegments)) continue;
                float r = Things.Reach(i.id, what) * 2f;
                Bounds b = new Bounds(Things.Middle(i.id), new Vector3(r, 0f, r));
                if (any) all.Encapsulate(b); else all = b;
                any = true;
            }
            return all;
        }

        /// <summary>The way the only building or prop faces, or the first of them.</summary>
        public static float GetAngle()
        {
            foreach (Instance i in selection) if (i is MoveableBuilding || i is MoveableProp) return Things.Angle(i.id);
            return 0f;
        }
    }

    public class MoveItTool : MoveTool
    {
        public enum ToolStates { Default, MouseDragging, RightDraggingClone, DrawingSelection, Cloning, Aligning, Picking, ToolActive }
        public enum MT_Tools { Off, Height, Inplace, Group, Slope, Mirror, MoveTo }

        public static MoveItTool instance;
        /// <summary>Prop Control and Tree Control turn it on, so that things keep their height. Here they always do.</summary>
        public static bool treeSnapping;
        internal Instance m_lastInstance = null;

        public static ToolStates ToolState { get; set; }

        /// <summary>Called by CS1_Select when it starts.</summary>
        public static void Connect() { Sort = typeof(MoveItTool); }

        /// <summary>Prop Control and Tree Control listen here for every change, so it has to be called, and there may only be one.</summary>
        public static void SetToolState(ToolStates state, MT_Tools tool, ushort toolPhase) { ToolState = state; }

        /// <summary>Find It asks for something to be placed here. When it gets a no, it gives the player the game's own tool. That is what happens until this mod can place something that is not in the city yet.</summary>
        public static bool PasteFromExternal(PrefabInfo prefab) { return false; }

        protected override void Awake() { base.Awake(); instance = this; }
        protected override void Told(int state) { SetToolState((ToolStates)state, MT_Tools.Off, 0); }
        protected override void Pressed(InstanceID id) { m_lastInstance = Instance.Of(id); }

        public override void Selected(InstanceID[] all)
        {
            HashSet<Instance> now = new HashSet<Instance>();
            foreach (InstanceID id in all) { Instance i = Instance.Of(id); if (i != null) now.Add(i); }
            Action.selection = now;
            SetToolState(ToolState, MT_Tools.Off, 0);
        }
    }
}
