using System.Collections.Generic;
using ColossalFramework.Math;
using UnityEngine;

namespace CS1Select
{
    /// <summary>
    /// Finds what is under the mouse and inside a rectangle. Runs in the simulation. The rules for what belongs together, and what wins when
    /// things lie on top of each other, are Move It's (MIT, Quboid and SamsamTS).
    /// </summary>
    public class Finder
    {
        private const int Grid = 270, Trees = 540;
        /// <summary>Nothing in the city is higher than this above the land behind it.</summary>
        private const float Highest = 400f;

        private readonly int[] _seen = new int[Grid * Grid];
        private readonly List<int> _squares = new List<int>();
        private int _round;
        private readonly Dictionary<ushort, ushort> _owner = new Dictionary<ushort, ushort>();

        /// <summary>What the player sees now, such as pipes only while the map of the water is open.</summary>
        public static ItemClass.Layer Seen
        {
            get
            {
                switch (InfoManager.instance.CurrentMode)
                {
                    case InfoManager.InfoMode.Water: case InfoManager.InfoMode.Heating: return ItemClass.Layer.Default | ItemClass.Layer.Markers | ItemClass.Layer.WaterPipes;
                    case InfoManager.InfoMode.Transport: return ItemClass.Layer.MetroTunnels | ItemClass.Layer.AirplanePaths | ItemClass.Layer.ShipPaths | ItemClass.Layer.BlimpPaths | ItemClass.Layer.HelicopterPaths | ItemClass.Layer.FerryPaths;
                    case InfoManager.InfoMode.Traffic: return ItemClass.Layer.Default | ItemClass.Layer.MetroTunnels;
                    case InfoManager.InfoMode.Underground: return ItemClass.Layer.MetroTunnels;
                    case InfoManager.InfoMode.Fishing: return ItemClass.Layer.Default | ItemClass.Layer.Markers | ItemClass.Layer.FishingPaths;
                    default: return ItemClass.Layer.Default | ItemClass.Layer.Markers;
                }
            }
        }

        /// <summary>How far away it was, in metres.</summary>
        public float Far { get; private set; }

        /// <param name="ground">Where the ray meets the land.</param>
        public InstanceID Under(Ray ray, float length, Vector3 ground, Filter filter, ItemClass.Layer seen, bool parts)
        {
            Along(ray, length, ground);
            Segment3 line = new Segment3(ray.origin, ray.origin + ray.direction.normalized * length);
            InstanceID found = new InstanceID();
            float nearest = 1f, t, more;
            bool houses = filter.Has(Kind.Buildings) || filter.Has(Kind.Surfaces), nodes = filter.Has(Kind.Nodes);
            Building[] buildings = BuildingManager.instance.m_buildings.m_buffer;
            NetNode[] allNodes = NetManager.instance.m_nodes.m_buffer;
            NetSegment[] segments = NetManager.instance.m_segments.m_buffer;
            PropInstance[] props = Props(filter);
            TreeInstance[] trees = TreeManager.instance.m_trees.m_buffer;
            InstanceID id = new InstanceID();
            foreach (int square in _squares)
            {
                int n = 0;
                if (houses) for (ushort b = BuildingManager.instance.m_buildingGrid[square]; b != 0 && n++ < buildings.Length; b = buildings[b].m_nextGridBuilding)
                {
                    BuildingInfo info = buildings[b].Info;
                    if (!Standing(ref buildings[b], info, seen) || !buildings[b].RayCast(b, line, out t) || t >= nearest) continue;
                    id.Building = Things.Whole(b);
                    if (!Lets(filter, id)) continue;
                    found = id; nearest = t;
                }
                n = 0;
                if (props != null) for (ushort p = PropManager.instance.m_propGrid[square]; p != 0 && n++ < props.Length; p = props[p].m_nextGridProp)
                {
                    PropInfo info = props[p].Info;
                    if ((props[p].m_flags & 3) != 1 || (object)info == null || (info.m_class.m_layer & seen) == 0 || !props[p].RayCast(p, line, out t, out more) || t >= nearest) continue;
                    id.Prop = p;
                    if (!Lets(filter, id)) continue;
                    found = id; nearest = t;
                }
                n = 0;
                if (nodes || houses) for (ushort k = NetManager.instance.m_nodeGrid[square]; k != 0 && n++ < allNodes.Length; k = allNodes[k].m_nextGridNode)
                {
                    if (!Shown(allNodes[k].m_flags, allNodes[k].Info, seen) || !Hits(ref allNodes[k], line, out t) || t >= nearest) continue;
                    ushort owner = parts ? (ushort)0 : NetNode.FindOwnerBuilding(k, 363f);
                    if (owner != 0) id.Building = Things.Whole(owner); else id.NetNode = k;
                    if (!Lets(filter, id)) continue;
                    found = id; nearest = t;
                }
                n = 0;
                for (ushort s = NetManager.instance.m_segmentGrid[square]; s != 0 && n++ < segments.Length; s = segments[s].m_nextGridSegment)
                {
                    NetInfo info = segments[s].Info;
                    if ((segments[s].m_flags & (NetSegment.Flags.Created | NetSegment.Flags.Deleted)) != NetSegment.Flags.Created || (object)info == null || (info.GetConnectionClass().m_layer & seen) == 0) continue;
                    if (!segments[s].RayCast(s, line, -1000f, false, out t, out more) || t >= nearest) continue;
                    ushort owner = parts ? (ushort)0 : NetSegment.FindOwnerBuilding(s, 363f);
                    if (owner != 0) id.Building = Things.Whole(owner);
                    else
                    {
                        // At its ends the player means the node.
                        float end;
                        if (nodes && (Hits(ref allNodes[segments[s].m_startNode], line, out end) || Hits(ref allNodes[segments[s].m_endNode], line, out end))) continue;
                        id.NetSegment = s;
                    }
                    if (!Lets(filter, id)) continue;
                    found = id; nearest = t;
                }
                if (!filter.Has(Kind.Trees)) continue;
                for (int i = 0; i < 4; i++)
                {
                    n = 0;
                    for (uint k = TreeManager.instance.m_treeGrid[TreeSquare(square, i)]; k != 0 && n++ < trees.Length; k = trees[k].m_nextGridTree)
                    {
                        TreeInfo info = trees[k].Info;
                        if ((trees[k].m_flags & 3) != 1 || (object)info == null || (info.m_class.m_layer & seen) == 0 || !trees[k].RayCast(k, line, out t, out more) || t >= nearest) continue;
                        id.Tree = k;
                        found = id; nearest = t;
                    }
                }
            }
            Far = nearest * length;
            return found;
        }

        /// <summary>The squares of the map below the ray. A high bridge or tower can stand far from the place where the ray meets the land.</summary>
        private void Along(Ray ray, float length, Vector3 ground)
        {
            _squares.Clear();
            _round++;
            Vector3 dir = ray.direction.normalized;
            float end = Mathf.Min(length, Vector3.Distance(ray.origin, ground)), start = dir.y < -0.01f ? Mathf.Clamp(end + Highest / dir.y, 0f, end) : Mathf.Max(0f, end - 2000f);
            float flat = Mathf.Sqrt(dir.x * dir.x + dir.z * dir.z), step = flat < 0.05f ? float.MaxValue : 48f / flat;
            for (float at = end; ; at -= step)
            {
                Vector3 p = ray.origin + dir * Mathf.Max(at, start);
                int x = Squares.At(p.x), z = Squares.At(p.z);
                for (int j = Mathf.Max(0, z - 1); j <= Mathf.Min(Grid - 1, z + 1); j++)
                    for (int i = Mathf.Max(0, x - 1); i <= Mathf.Min(Grid - 1, x + 1); i++)
                    {
                        int s = j * Grid + i;
                        if (_seen[s] == _round) continue;
                        _seen[s] = _round;
                        _squares.Add(s);
                    }
                if (at <= start) break;
            }
        }

        private static int TreeSquare(int square, int quarter) { return (square / Grid * 2 + quarter / 2) * Trees + square % Grid * 2 + quarter % 2; }

        /// <summary>The props to look among, or null. Decals are props too, and so are many surfaces.</summary>
        private static PropInstance[] Props(Filter filter)
        {
            return Things.HasProps && (filter.Has(Kind.Props) || filter.Has(Kind.Decals) || filter.Has(Kind.Surfaces)) ? PropManager.instance.m_props.m_buffer : null;
        }

        private static bool Lets(Filter filter, InstanceID id)
        {
            PrefabInfo what = Things.What(id);
            return (object)what != null && filter.Lets(Things.Of(id, what));
        }

        private static bool Standing(ref Building b, BuildingInfo info, ItemClass.Layer seen)
        {
            // Some mods hide a building and put something else in its place.
            const Building.Flags hidden = (Building.Flags)0x8000000;
            return (b.m_flags & (Building.Flags.Created | Building.Flags.Deleted | hidden)) == Building.Flags.Created && (object)info != null && (info.m_class.m_layer & seen) != 0;
        }

        private static bool Shown(NetNode.Flags flags, NetInfo info, ItemClass.Layer seen)
        {
            return (flags & (NetNode.Flags.Created | NetNode.Flags.Deleted)) == NetNode.Flags.Created && (object)info != null && (info.GetConnectionClass().m_layer & seen) != 0;
        }

        private static bool Hits(ref NetNode node, Segment3 line, out float t)
        {
            NetInfo info = node.Info;
            t = 0f;
            if ((object)info == null || !Segment1.Intersect(line.a.y, line.b.y, node.m_position.y, out t)) return false;
            return Vector3.Distance(line.Position(t), node.m_position) < Mathf.Max(3f, info.m_netAI.GetCollisionHalfWidth());
        }

        /// <summary>Which building each node belongs to. Has to be asked for before the rectangle is used.</summary>
        public void Learn()
        {
            _owner.Clear();
            Building[] buildings = BuildingManager.instance.m_buildings.m_buffer;
            NetNode[] nodes = NetManager.instance.m_nodes.m_buffer;
            for (int b = 1; b < buildings.Length; b++)
            {
                if (buildings[b].m_flags == Building.Flags.None) continue;
                int n = 0;
                for (ushort k = buildings[b].m_netNode; k != 0 && n++ < nodes.Length; k = nodes[k].m_nextBuildingNode) _owner[k] = (ushort)b;
            }
        }

        public List<InstanceID> Inside(Box box, Filter filter, ItemClass.Layer seen, bool parts)
        {
            HashSet<InstanceID> found = new HashSet<InstanceID>();
            if (!box.Any) return new List<InstanceID>();
            float minX, minZ, maxX, maxZ;
            box.Around(out minX, out minZ, out maxX, out maxZ);
            bool houses = filter.Has(Kind.Buildings) || filter.Has(Kind.Surfaces);
            Building[] buildings = BuildingManager.instance.m_buildings.m_buffer;
            NetNode[] nodes = NetManager.instance.m_nodes.m_buffer;
            NetSegment[] segments = NetManager.instance.m_segments.m_buffer;
            PropInstance[] props = Props(filter);
            TreeInstance[] trees = TreeManager.instance.m_trees.m_buffer;
            InstanceID id = new InstanceID();
            // The game lists a road by the place between its ends, and its middle can be in the next square.
            for (int z = Squares.At(minZ - 64f); z <= Squares.At(maxZ + 64f); z++)
                for (int x = Squares.At(minX - 64f); x <= Squares.At(maxX + 64f); x++)
                {
                    int square = z * Grid + x, n = 0;
                    if (houses) for (ushort b = BuildingManager.instance.m_buildingGrid[square]; b != 0 && n++ < buildings.Length; b = buildings[b].m_nextGridBuilding)
                    {
                        if (!Standing(ref buildings[b], buildings[b].Info, seen) || !box.Has(buildings[b].m_position.x, buildings[b].m_position.z)) continue;
                        id.Building = Things.Whole(b);
                        if (Lets(filter, id)) found.Add(id);
                    }
                    n = 0;
                    if (props != null) for (ushort p = PropManager.instance.m_propGrid[square]; p != 0 && n++ < props.Length; p = props[p].m_nextGridProp)
                    {
                        PropInfo info = props[p].Info;
                        Vector3 at = props[p].Position;
                        if ((props[p].m_flags & 3) != 1 || (object)info == null || (info.m_class.m_layer & seen) == 0 || !box.Has(at.x, at.z)) continue;
                        id.Prop = p;
                        if (Lets(filter, id)) found.Add(id);
                    }
                    n = 0;
                    ushort owner;
                    for (ushort k = NetManager.instance.m_nodeGrid[square]; k != 0 && n++ < nodes.Length; k = nodes[k].m_nextGridNode)
                    {
                        if (!Shown(nodes[k].m_flags, nodes[k].Info, seen) || !box.Has(nodes[k].m_position.x, nodes[k].m_position.z)) continue;
                        if (!parts && _owner.TryGetValue(k, out owner)) id.Building = Things.Whole(owner); else id.NetNode = k;
                        if (Lets(filter, id)) found.Add(id);
                    }
                    n = 0;
                    for (ushort s = NetManager.instance.m_segmentGrid[square]; s != 0 && n++ < segments.Length; s = segments[s].m_nextGridSegment)
                    {
                        NetInfo info = segments[s].Info;
                        Vector3 at = segments[s].m_bounds.center;
                        if ((segments[s].m_flags & (NetSegment.Flags.Created | NetSegment.Flags.Deleted)) != NetSegment.Flags.Created || (object)info == null || (info.GetConnectionClass().m_layer & seen) == 0 || !box.Has(at.x, at.z)) continue;
                        ushort other;
                        if (!parts && _owner.TryGetValue(segments[s].m_startNode, out owner) && _owner.TryGetValue(segments[s].m_endNode, out other) && owner == other) id.Building = Things.Whole(owner);
                        else id.NetSegment = s;
                        if (Lets(filter, id)) found.Add(id);
                    }
                    if (!filter.Has(Kind.Trees)) continue;
                    for (int i = 0; i < 4; i++)
                    {
                        n = 0;
                        for (uint k = TreeManager.instance.m_treeGrid[TreeSquare(square, i)]; k != 0 && n++ < trees.Length; k = trees[k].m_nextGridTree)
                        {
                            TreeInfo info = trees[k].Info;
                            Vector3 at = trees[k].Position;
                            if ((trees[k].m_flags & 3) != 1 || (object)info == null || (info.m_class.m_layer & seen) == 0 || !box.Has(at.x, at.z)) continue;
                            id.Tree = k;
                            found.Add(id);
                        }
                    }
                }
            return new List<InstanceID>(found);
        }
    }
}
