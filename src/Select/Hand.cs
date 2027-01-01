using System;
using System.Collections.Generic;
using System.Reflection;

namespace CS1Select
{
    /// <summary>Puts the tool for something in the player's hand, ready to build it.</summary>
    public static class Hand
    {
        private static readonly string[] Others = { "m_elevatedInfo", "m_bridgeInfo", "m_slopeInfo", "m_tunnelInfo" };
        private static Dictionary<NetInfo, NetInfo> _ground;

        /// <summary>Forgets the roads. The next city can have others.</summary>
        public static void Forget() { _ground = null; }

        /// <summary>What something in the city was built as, or null.</summary>
        public static PrefabInfo What(InstanceID id)
        {
            switch (id.Type)
            {
                case InstanceType.Prop: return PropManager.instance.m_props.m_buffer[id.Prop].Info;
                case InstanceType.Tree: return TreeManager.instance.m_trees.m_buffer[id.Tree].Info;
                case InstanceType.NetSegment: return Ground(NetManager.instance.m_segments.m_buffer[id.NetSegment].Info);
                case InstanceType.Building:
                    // Parts of a larger building are not built alone.
                    ushort whole = Building.FindParentBuilding(id.Building);
                    return BuildingManager.instance.m_buildings.m_buffer[whole != 0 ? whole : id.Building].Info;
                default: return null;
            }
        }

        /// <summary>A bridge or a tunnel is built with the road on the ground, by going up or down.</summary>
        private static NetInfo Ground(NetInfo road)
        {
            if (road == null) return null;
            if (_ground == null)
            {
                Dictionary<NetInfo, NetInfo> all = new Dictionary<NetInfo, NetInfo>();
                for (uint i = 0; i < PrefabCollection<NetInfo>.LoadedCount(); i++)
                {
                    NetInfo r = PrefabCollection<NetInfo>.GetLoaded(i);
                    if (r == null || r.m_netAI == null) continue;
                    foreach (string name in Others)
                    {
                        FieldInfo f = r.m_netAI.GetType().GetField(name);
                        NetInfo other = f == null ? null : f.GetValue(r.m_netAI) as NetInfo;
                        if (other != null && other != r && !all.ContainsKey(other)) all.Add(other, r);
                    }
                }
                _ground = all;
            }
            NetInfo ground;
            return _ground.TryGetValue(road, out ground) ? ground : road;
        }

        /// <returns>False when it cannot be built.</returns>
        public static bool Take(PrefabInfo what)
        {
            if (what is PropInfo) { PropTool t = ToolsModifierControl.SetTool<PropTool>(); if (t == null) return false; t.m_prefab = (PropInfo)what; t.m_mode = PropTool.Mode.Single; return true; }
            if (what is TreeInfo) { TreeTool t = ToolsModifierControl.SetTool<TreeTool>(); if (t == null) return false; t.m_prefab = (TreeInfo)what; t.m_mode = TreeTool.Mode.Single; return true; }
            if (what is BuildingInfo) { BuildingTool t = ToolsModifierControl.SetTool<BuildingTool>(); if (t == null) return false; t.m_prefab = (BuildingInfo)what; t.m_relocate = 0; return true; }
            if (what is NetInfo) { NetTool t = ToolsModifierControl.SetTool<NetTool>(); if (t == null) return false; t.m_prefab = (NetInfo)what; return true; }
            return false;
        }
    }
}
