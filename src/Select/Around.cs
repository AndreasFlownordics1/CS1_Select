using System;
using System.Collections.Generic;
using UnityEngine;

namespace CS1Select
{
    /// <summary>What has to be worked out again when buildings and roads have been moved, made or taken away: land, zones, power and water.</summary>
    public static class Around
    {
        /// <summary>Marks the land that a building or a road stands on now. Props and trees change nothing around them.</summary>
        public static void Mark(Squares squares, InstanceID id)
        {
            PrefabInfo what = id.Type == InstanceType.Prop || id.Type == InstanceType.Tree ? null : Things.What(id);
            if ((object)what == null) return;
            if (id.Type != InstanceType.NetSegment)
            {
                Vector3 at = Things.At(id);
                float r = Things.Reach(id, what) + 8f;
                squares.Add(at.x - r, at.z - r, at.x + r, at.z + r);
                return;
            }
            NetSegment s = NetManager.instance.m_segments.m_buffer[id.NetSegment];
            Vector3 a = NetManager.instance.m_nodes.m_buffer[s.m_startNode].m_position, b = NetManager.instance.m_nodes.m_buffer[s.m_endNode].m_position, c = a, d = b;
            float side = s.Info.m_halfWidth + 8f;
            NetSegment.CalculateMiddlePoints(a, s.m_startDirection, b, s.m_endDirection, true, true, out c, out d);
            squares.Add(Mathf.Min(a.x, b.x, Mathf.Min(c.x, d.x)) - side, Mathf.Min(a.z, b.z, Mathf.Min(c.z, d.z)) - side, Mathf.Max(a.x, b.x, Mathf.Max(c.x, d.x)) + side, Mathf.Max(a.z, b.z, Mathf.Max(c.z, d.z)) + side);
        }

        /// <summary>
        /// How long a road is from node to node, seen from above. The game's own length is that of the lanes, and they stop at the edge of a
        /// crossing.
        /// </summary>
        public static float Along(ushort segment)
        {
            NetSegment s = NetManager.instance.m_segments.m_buffer[segment];
            Vector3 a = NetManager.instance.m_nodes.m_buffer[s.m_startNode].m_position, d = NetManager.instance.m_nodes.m_buffer[s.m_endNode].m_position, b, c;
            a.y = d.y = 0f;
            NetSegment.CalculateMiddlePoints(a, s.m_startDirection, d, s.m_endDirection, true, true, out b, out c);
            b.y = c.y = 0f;
            ColossalFramework.Math.Bezier3 line = new ColossalFramework.Math.Bezier3 { a = a, b = b, c = c, d = d };
            float far = 0f;
            Vector3 last = a;
            for (int i = 1; i <= 16; i++) { Vector3 next = line.Position(i / 16f); far += (next - last).magnitude; last = next; }
            return far;
        }

        /// <summary>Works out again what lies on the marked land, and takes the marks away.</summary>
        public static void Settle(Squares squares) { foreach (Squares.Piece p in squares.Take()) Settle(p); }

        /// <summary>
        /// The squares for houses along a road are made again where the road is now. When there are as many as before, they keep what the player has
        /// painted on them. After Move It they are empty, unless the old ones happen to lie in the same place.
        /// </summary>
        public static void Zones(ushort segment)
        {
            NetSegment[] roads = NetManager.instance.m_segments.m_buffer;
            if ((roads[segment].m_flags & NetSegment.Flags.Created) == 0) return;
            ZoneBlock[] old = Blocks(segment);
            Release(ref roads[segment].m_blockStartLeft);
            Release(ref roads[segment].m_blockStartRight);
            Release(ref roads[segment].m_blockEndLeft);
            Release(ref roads[segment].m_blockEndRight);
            NetSegment.Flags2 chosen = NetTool.m_zoneGridFlags;
            try
            {
                NetTool.m_zoneGridFlags = Sides(roads[segment].m_flags2, old);
                roads[segment].Info.m_netAI.CreateSegment(segment, ref roads[segment]);
            }
            finally { NetTool.m_zoneGridFlags = chosen; }
            Paint(segment, old);
        }

        /// <summary>The four parts of the squares along a road, as they are now.</summary>
        public static ZoneBlock[] Blocks(ushort segment)
        {
            NetSegment s = NetManager.instance.m_segments.m_buffer[segment];
            ZoneBlock[] blocks = ZoneManager.instance.m_blocks.m_buffer;
            return new ZoneBlock[] { blocks[s.m_blockStartLeft], blocks[s.m_blockStartRight], blocks[s.m_blockEndLeft], blocks[s.m_blockEndRight] };
        }

        /// <summary>
        /// The game gives a road squares on the sides that are chosen for new roads right now. This one has made its own choice when it was built.
        /// </summary>
        public static NetSegment.Flags2 Sides(NetSegment.Flags2 flags, ZoneBlock[] blocks)
        {
            NetSegment.Flags2 own = flags & NetSegment.Flags2.ZoneBoth;
            return own != 0 ? own : Array.Exists(blocks, delegate(ZoneBlock b) { return b.m_flags != 0; }) ? NetSegment.Flags2.ZoneBoth : NetSegment.Flags2.ZoneNone;
        }

        /// <summary>Paints the squares along a road as they were, where there are as many as then.</summary>
        public static void Paint(ushort segment, ZoneBlock[] old)
        {
            NetSegment s = NetManager.instance.m_segments.m_buffer[segment];
            ZoneBlock[] blocks = ZoneManager.instance.m_blocks.m_buffer;
            ushort[] now = { s.m_blockStartLeft, s.m_blockStartRight, s.m_blockEndLeft, s.m_blockEndRight };
            for (int i = 0; i < 4; i++)
            {
                if (now[i] == 0 || old[i].m_flags == 0 || blocks[now[i]].RowCount != old[i].RowCount) continue;
                blocks[now[i]].m_zone1 = old[i].m_zone1;
                blocks[now[i]].m_zone2 = old[i].m_zone2;
            }
        }

        private static void Release(ref ushort block)
        {
            if (block == 0) return;
            ZoneManager.instance.ReleaseBlock(block);
            block = 0;
        }

        private static void Settle(Squares.Piece p)
        {
            // Land that lies in the same piece may not be asked for right at its edge.
            const float edge = 32f, far = 256f;
            VehicleManager.instance.UpdateParkedVehicles(p.MinX, p.MinZ, p.MaxX, p.MaxZ);
            TerrainModify.UpdateArea(p.MinX - edge, p.MinZ - edge, p.MaxX + edge, p.MaxZ + edge, true, true, false);
            BuildingManager.instance.ZonesUpdated(p.MinX - edge, p.MinZ - edge, p.MaxX + edge, p.MaxZ + edge);
            PropManager.instance.UpdateProps(p.MinX, p.MinZ, p.MaxX, p.MaxZ);
            TreeManager.instance.UpdateTrees(p.MinX, p.MinZ, p.MaxX, p.MaxZ);
            ElectricityManager.instance.UpdateGrid(p.MinX - far, p.MinZ - far, p.MaxX + far, p.MaxZ + far);
            WaterManager.instance.UpdateGrid(p.MinX - far, p.MinZ - far, p.MaxX + far, p.MaxZ + far);
            RenderManager render = RenderManager.instance;
            for (int z = Squares.At(p.MinZ) * 45 / 270; z <= Squares.At(p.MaxZ - 1f) * 45 / 270; z++)
                for (int x = Squares.At(p.MinX) * 45 / 270; x <= Squares.At(p.MaxX - 1f) * 45 / 270; x++)
                {
                    int g = z * 45 + x;
                    if (render.m_groups[g] == null) continue;
                    render.m_groups[g].SetAllLayersDirty();
                    render.m_updatedGroups1[g >> 6] |= 1uL << g;
                    render.m_groupsUpdated1 = true;
                }
        }
    }
}
