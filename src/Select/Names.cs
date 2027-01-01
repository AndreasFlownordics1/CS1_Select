using System.Collections.Generic;
using UnityEngine;

namespace CS1Select
{
    /// <summary>
    /// The names of streets. The game makes the name from a number in each piece of road, and gives the same one to all the pieces in a line. When
    /// a road is joined to another, is turned or leaves the city, the number spreads to the whole street. So the whole street is remembered.
    /// Move It does not do that, and then a street can keep the name of another after undo. In the simulation.
    /// </summary>
    public class Names
    {
        private struct Name { public InstanceID Road; public uint Built; public ushort Seed; }

        /// <summary>No street is that long, and a city with one that is keeps working.</summary>
        private const int Most = 4000;

        private readonly List<Name> _all = new List<Name>();
        private readonly HashSet<ushort> _taken = new HashSet<ushort>();

        /// <summary>The street a road is a part of, and those it meets in its ends. When it is turned, it can come to lie in line with them.</summary>
        public void Add(ushort road)
        {
            NetManager m = NetManager.instance;
            Street(road);
            NetSegment d = m.m_segments.m_buffer[road];
            foreach (ushort k in new ushort[] { d.m_startNode, d.m_endNode })
                for (int i = 0; i < 8; i++) if (m.m_nodes.m_buffer[k].GetSegment(i) != 0) Street(m.m_nodes.m_buffer[k].GetSegment(i));
        }

        private void Street(ushort road)
        {
            if (_taken.Contains(road)) return;
            NetManager m = NetManager.instance;
            Queue<ushort> next = new Queue<ushort>();
            next.Enqueue(road);
            while (next.Count > 0 && _all.Count < Most)
            {
                ushort s = next.Dequeue();
                NetSegment d = m.m_segments.m_buffer[s];
                if ((d.m_flags & NetSegment.Flags.Created) == 0 || !_taken.Add(s)) continue;
                _all.Add(new Name { Road = new InstanceID { NetSegment = s }, Built = Things.Built(new InstanceID { NetSegment = s }), Seed = d.m_nameSeed });
                foreach (ushort k in new ushort[] { d.m_startNode, d.m_endNode })
                    for (int i = 0; i < 8; i++)
                    {
                        ushort other = m.m_nodes.m_buffer[k].GetSegment(i);
                        if (other == 0 || _taken.Contains(other)) continue;
                        Vector3 one = d.GetDirection(k), two = m.m_segments.m_buffer[other].GetDirection(k);
                        // In line by the game's own rule, or with the same name already.
                        if (m.m_segments.m_buffer[other].m_nameSeed == d.m_nameSeed || (m.m_nodes.m_buffer[k].m_flags & NetNode.Flags.Junction) == 0 || one.x * two.x + one.z * two.z <= -0.93f) next.Enqueue(other);
                    }
            }
        }

        /// <summary>
        /// Now, and once more after the game has looked at the roads. It chooses again for each road that has changed, and does not always come to
        /// the same as before.
        /// </summary>
        public void GiveBack()
        {
            if (_all.Count == 0) return;
            Give();
            lock (Late) if (!Late.Contains(this)) Late.Add(this);
        }

        private static readonly List<Names> Late = new List<Names>();

        /// <summary>In every frame, in the thread that draws.</summary>
        public static void Tick()
        {
            lock (Late) if (Late.Count == 0) return;
            SimulationManager.instance.AddAction(Again);
        }

        /// <summary>Also before anything new is done, so that it does not undo that.</summary>
        public static void Again()
        {
            // The game has not looked yet.
            if (NetManager.instance.m_segmentsUpdated || NetManager.instance.m_nodesUpdated) return;
            Names[] all;
            lock (Late) { all = Late.ToArray(); Late.Clear(); }
            foreach (Names n in all) n.Give();
        }

        public static void Forget() { lock (Late) Late.Clear(); }

        private void Give()
        {
            NetSegment[] roads = NetManager.instance.m_segments.m_buffer;
            foreach (Name n in _all)
            {
                ushort s = n.Road.NetSegment;
                if ((roads[s].m_flags & NetSegment.Flags.Created) == 0 || Things.Built(n.Road) != n.Built || roads[s].m_nameSeed == n.Seed) continue;
                roads[s].m_nameSeed = n.Seed;
                NetManager.instance.m_updateNameVisibility.Add(s);
                NetManager.instance.UpdateSegmentRenderer(s, false);
            }
        }

        /// <summary>Roads are back with other numbers.</summary>
        public void Swap(Dictionary<uint, uint> now)
        {
            for (int i = 0; i < _all.Count; i++)
            {
                uint to;
                Name n = _all[i];
                if (!now.TryGetValue(n.Road.RawData, out to)) continue;
                n.Road = new InstanceID { RawData = to };
                if (Things.There(n.Road)) n.Built = Things.Built(n.Road);
                _all[i] = n;
            }
        }
    }
}
