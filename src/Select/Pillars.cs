using ColossalFramework.Math;
using UnityEngine;

namespace CS1Select
{
    /// <summary>
    /// The pillars below bridges. The game makes one when a road is updated and there is room, chooses the kind by how high the road is for some
    /// networks, and never moves it sideways or takes it away. The height it goes by is only written down when the road is built, so with Move It
    /// a lifted path keeps its short pillars. Everything here runs in the simulation.
    /// </summary>
    public static class Pillars
    {
        /// <summary>The node a building is the pillar of, or 0.</summary>
        public static ushort Under(ushort building)
        {
            Building[] all = BuildingManager.instance.m_buildings.m_buffer;
            return (all[building].m_flags & Building.Flags.Untouchable) == 0 || all[building].m_parentBuilding != 0 ? (ushort)0 : all[building].FindParentNode(building);
        }

        /// <summary>
        /// Whether there is room for one. The same question the game asks before it makes one, but the game only asks when there is none, and would
        /// find the pillar in its own way.
        /// </summary>
        public static bool Room(ushort node, BuildingInfo kind, Vector3 at, float angle)
        {
            float less = kind.m_placementMode == BuildingInfo.PlacementMode.Roadside || kind.m_placementMode == BuildingInfo.PlacementMode.PathsideOrGround ? 0.8f : 0f, round = kind.m_circular ? 0.7f : 1f;
            Vector2 x = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)), z = new Vector2(x.y, -x.x), middle = VectorUtils.XZ(at);
            x *= (kind.m_cellWidth * 4f - less) * round;
            z *= (kind.m_cellLength * 4f - less) * round;
            Quad2 area = new Quad2 { a = middle - x - z, b = middle - x + z, c = middle + x + z, d = middle + x - z };
            ItemClass.CollisionType how = kind.m_buildingAI.GetCollisionType();
            float low = how == ItemClass.CollisionType.Elevated ? at.y + kind.m_generatedInfo.m_min.y : Mathf.Min(at.y, TerrainManager.instance.SampleRawHeightSmooth(at)), high = at.y + kind.m_generatedInfo.m_size.y;
            return !NetManager.instance.OverlapQuad(area, low, high, how, kind.m_class.m_layer, node, 0, 0, null)
                && !BuildingManager.instance.OverlapQuad(area, low, high, how, kind.m_class.m_layer, NetManager.instance.m_nodes.m_buffer[node].m_building, node, 0, null);
        }

        /// <summary>Writes down how high a node is over the land after it has been lifted. The game chooses the pillar by it the next time it looks.</summary>
        /// <param name="up">How much higher over the land it is than when it had this height.</param>
        public static void Raise(ushort node, byte elevation, bool onGround, float up)
        {
            NetNode[] nodes = NetManager.instance.m_nodes.m_buffer;
            NetInfo info = nodes[node].Info;
            if ((object)info == null || !info.m_netAI.IsOverground() || (nodes[node].m_flags & NetNode.Flags.Underground) != 0) return;
            if (Mathf.Abs(up) >= 0.05f)
            {
                float high = elevation + up;
                // The same rule as when the game builds it.
                onGround = high <= 0.1f;
                elevation = onGround ? (byte)0 : (byte)Mathf.Clamp(Mathf.RoundToInt(high), 1, 255);
            }
            nodes[node].m_elevation = elevation;
            nodes[node].m_flags = onGround ? nodes[node].m_flags | NetNode.Flags.OnGround : nodes[node].m_flags & ~NetNode.Flags.OnGround;
        }

        /// <summary>
        /// What stood below a node. When a bridge ends in a road on the ground, the node becomes a part of that road, and the game takes the pillar
        /// away. It makes a new one with another number when the bridge is alone again.
        /// </summary>
        public class Stand
        {
            private readonly uint _number;
            private readonly BuildingInfo _kind;
            private readonly Vector3 _at;
            private readonly float _angle;
            private readonly Building.Flags _flags;

            public Stand(ushort node)
            {
                ushort b = NetManager.instance.m_nodes.m_buffer[node].m_building;
                if (b == 0 || !Things.There(new InstanceID { Building = b })) return;
                Building d = BuildingManager.instance.m_buildings.m_buffer[b];
                _number = b; _kind = d.Info; _at = d.m_position; _angle = d.m_angle; _flags = d.m_flags;
            }

            public void GiveBack(ushort node)
            {
                ushort b = NetManager.instance.m_nodes.m_buffer[node].m_building;
                if (b != 0 && b == _number && (object)BuildingManager.instance.m_buildings.m_buffer[b].Info == (object)_kind) return;
                if (b != 0) Remove(node);
                if (_number != 0) Make(node, _kind, _at, _angle, _number, _flags);
            }
        }

        public static void Remove(ushort node)
        {
            NetNode[] nodes = NetManager.instance.m_nodes.m_buffer;
            ushort b = nodes[node].m_building;
            nodes[node].m_building = 0;
            if (b != 0) BuildingManager.instance.ReleaseBuilding(b);
        }

        /// <summary>Makes one as it was, also where the game would not.</summary>
        public static InstanceID Make(ushort node, BuildingInfo kind, Vector3 at, float angle, uint number, Building.Flags flags)
        {
            BuildingManager m = BuildingManager.instance;
            Randomizer dice = Numbers.For(m.m_buildings, number);
            ushort b;
            if (!m.CreateBuilding(out b, ref dice, kind, at, angle, 0, NetManager.instance.m_nodes.m_buffer[node].m_buildIndex + 1)) return InstanceID.Empty;
            m.m_buildings.m_buffer[b].m_flags = flags;
            NetManager.instance.m_nodes.m_buffer[node].m_building = b;
            return new InstanceID { Building = b };
        }
    }
}
