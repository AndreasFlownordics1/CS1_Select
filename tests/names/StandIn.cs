// The names other mods look for in Move It, and nothing behind them. It shows the smallest file that can take Move It's place, and it is
// the pattern for the real one. MOVEIT.md says who uses what. The names and types are Move It's own (MIT, Quboid and SamsamTS).
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

[assembly: AssemblyVersion("3.0.0.0")]

namespace MoveIt
{
    public abstract class Instance { public InstanceID id { get; set; } }
    public class MoveableProp : Instance { }
    public class MoveableTree : Instance { }

    public abstract class Action
    {
#if !NO_SELECTION
        public static HashSet<Instance> selection = new HashSet<Instance>();
#endif
        public static Bounds GetTotalBounds(bool ignoreSegments, bool excludeNetworks) { return default(Bounds); }
        public static float GetAngle() { return 0f; }
    }

    public class MoveItTool : ToolBase
    {
        public enum ToolStates { Default, MouseDragging, RightDraggingClone, DrawingSelection, Cloning, Aligning, Picking, ToolActive }
        public enum MT_Tools { Off, Height, Inplace, Group, Slope, Mirror, MoveTo }
        public static MoveItTool instance;
        public static bool treeSnapping;
        internal Instance m_lastInstance = null;
#if NO_STATE
        private static ToolStates ToolState;
#else
        public static ToolStates ToolState { get; set; }
#endif
        public static void SetToolState(ToolStates state, MT_Tools tool, ushort toolPhase) { ToolState = state; }
        public static bool PasteFromExternal(PrefabInfo prefab) { return false; }
        public Instance Last { get { return m_lastInstance; } }
    }
}
