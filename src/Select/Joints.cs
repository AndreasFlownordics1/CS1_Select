using System;
using System.Collections.Generic;
using UnityEngine;

namespace CS1Select
{
    /// <summary>Two nodes that become one. The first of them leaves the city, and its roads go to the other.</summary>
    public struct Pair { public InstanceID Gone, Stays; }

    /// <summary>
    /// Which nodes can become one. The distance and the kinds are the same as in Move It (MIT, Quboid and SamsamTS). It joins copies only. Here a
    /// node that is dragged can join too, also one that belongs to a station.
    /// </summary>
    public static class Joints
    {
        /// <summary>In metres, also up and down. A road below a bridge is not joined to it.</summary>
        public const float Near = 3f;
        /// <summary>These cannot leave the city by themselves.</summary>
        private const NetNode.Flags Bound = NetNode.Flags.Untouchable | NetNode.Flags.Outside;

        private static NetNode[] Nodes { get { return NetManager.instance.m_nodes.m_buffer; } }

        public static bool There(ushort k) { return k != 0 && (Nodes[k].m_flags & (NetNode.Flags.Created | NetNode.Flags.Deleted | NetNode.Flags.Temporary)) == NetNode.Flags.Created && (object)Nodes[k].Info != null; }
        public static bool IsBound(ushort k) { return (Nodes[k].m_flags & Bound) != 0; }

        /// <summary>Whether something with this many roads can become one with a node in the city.</summary>
        public static bool Fit(NetInfo kind, int roads, bool bound, ushort k)
        {
            if (!There(k) || (bound && IsBound(k))) return false;
            ItemClass a = kind.m_class, b = Nodes[k].Info.m_class;
            return a.m_service == b.m_service && a.m_subService == b.m_subService && roads + Nodes[k].CountSegments() <= 8;
        }

        public static bool Fit(ushort a, ushort b)
        {
            if (a == b || !There(a) || !Fit(Nodes[a].Info, Nodes[a].CountSegments(), IsBound(a), b)) return false;
            // The road between them would begin and end in the same place.
            for (int i = 0; i < 8; i++) if (Nodes[a].GetSegment(i) != 0 && Other(Nodes[a].GetSegment(i), a) == b) return false;
            return true;
        }

        /// <summary>The node in the other end of a road.</summary>
        public static ushort Other(ushort road, ushort node)
        {
            NetSegment[] roads = NetManager.instance.m_segments.m_buffer;
            return roads[road].m_startNode == node ? roads[road].m_endNode : roads[road].m_startNode;
        }

        /// <summary>The nearest node in the city, or 0.</summary>
        /// <param name="flat">Seen from above.</param>
        public static ushort Nearest(Vector3 at, float reach, bool flat, Predicate<ushort> fits)
        {
            NetNode[] nodes = Nodes;
            ushort[] grid = NetManager.instance.m_nodeGrid;
            ushort found = 0;
            float nearest = reach * reach;
            for (int z = Squares.At(at.z - reach); z <= Squares.At(at.z + reach); z++)
                for (int x = Squares.At(at.x - reach); x <= Squares.At(at.x + reach); x++)
                {
                    int n = 0;
                    for (ushort k = grid[z * Squares.Count + x]; k != 0 && n++ < nodes.Length; k = nodes[k].m_nextGridNode)
                    {
                        Vector3 d = nodes[k].m_position - at;
                        if (flat) d.y = 0f;
                        float far = d.sqrMagnitude;
                        if (far >= nearest || !There(k) || !fits(k)) continue;
                        nearest = far;
                        found = k;
                    }
                }
            return found;
        }

        /// <summary>One that has just come to where it is.</summary>
        public struct Moved
        {
            public ushort Node;
            /// <summary>Where it came from. Two nodes that the player has put close to each other before stay two.</summary>
            public Vector3 From;
            public bool IsNew;
        }

        public static List<Pair> Find(List<Moved> moved)
        {
            HashSet<ushort> own = new HashSet<ushort>();
            foreach (Moved m in moved) own.Add(m.Node);
            List<Pair> pairs = new List<Pair>();
            foreach (Moved m in moved)
            {
                if (!There(m.Node)) continue;
                Moved one = m;
                ushort k = Nearest(Nodes[m.Node].m_position, Near, false, delegate(ushort b) { return !own.Contains(b) && (one.IsNew || !WasNear(one.From, b)) && Fit(one.Node, b); });
                if (k == 0) continue;
                own.Add(k);
                bool stays = IsBound(m.Node);
                pairs.Add(new Pair { Gone = new InstanceID { NetNode = stays ? k : m.Node }, Stays = new InstanceID { NetNode = stays ? m.Node : k } });
            }
            return pairs;
        }

        public static bool WasNear(Vector3 from, ushort k) { return (Nodes[k].m_position - from).sqrMagnitude < Near * Near; }
    }
}
