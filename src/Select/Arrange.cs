using System;
using System.Collections.Generic;

namespace CS1Select
{
    /// <summary>One thing that is given a new place among others. In metres and radians. No Unity types.</summary>
    public class Placed
    {
        /// <summary>A road out from a node, and what is in its other end.</summary>
        public struct Way { public uint To; public float X, Y, Z, Long; }

        public uint Id;
        public float X, Y, Z, Angle, Land;
        /// <summary>It has a front. Trees and nodes have none.</summary>
        public bool Turns;
        /// <summary>It is a node, and these are its roads. Null for everything else.</summary>
        public List<Way> Roads;
        /// <summary>The player has lifted it, or it has a height of its own like a node.</summary>
        public bool Lifted;

        /// <summary>How far it goes, and how much it turns around itself.</summary>
        public Motion By;
        /// <summary>It is put on the land, and follows it from now on.</summary>
        public bool ToLand;
    }

    /// <summary>
    /// A way to bring many things in order. Counted out once. When it is done again, everything comes to the same places, also when it was by chance.
    /// The rules are from Move It (MIT, Quboid and SamsamTS). What is done in another way says why.
    /// </summary>
    public class Plan
    {
        /// <summary>For the list of changes, and for when there was nothing to do.</summary>
        public string Did, Cannot;
        /// <summary>Roads between two of the things become straight.</summary>
        public bool Straight;
        /// <summary>The nodes at the ends of the roads are used when only roads are selected. Move It does nothing then.</summary>
        public bool Ends;
        /// <summary>It is about the land, and tunnels are left where they are.</summary>
        public bool Surface;
        /// <summary>Everything is turned as one, and this is how far.</summary>
        public Motion? Whole;
        /// <summary>Finds out where they go. With no change there is nothing to do.</summary>
        public Action<List<Placed>> Make;
    }

    public static class Arrange
    {
        private const float Lowest = 0f, Highest = 1000f, Turn = (float)(Math.PI * 2);

        private static float Within(float y) { return Math.Max(Lowest, Math.Min(Highest, y)); }
        private static void Lift(Placed p, float to) { p.By = new Motion(0f, Within(to) - p.Y, 0f, 0f); }

        /// <summary>All of them in the same height.</summary>
        public static void Level(List<Placed> all, float y) { foreach (Placed p in all) Lift(p, y); }

        /// <summary>Down or up to the land. What lies there already is left to the game.</summary>
        public static void Ground(List<Placed> all)
        {
            foreach (Placed p in all)
            {
                if (!p.Lifted) continue;
                p.ToLand = p.Roads == null;
                p.By = new Motion(0f, p.Land - p.Y, 0f, 0f);
            }
        }

        /// <summary>
        /// An even slope between the two that are farthest from each other. When it is one road, the slope follows it, so that a ramp that bends rises
        /// just as much all the way. Move It always counts in a straight line. One node alone comes between its two neighbours.
        /// </summary>
        public static void Slope(List<Placed> all)
        {
            if (all.Count == 1)
            {
                Placed one = all[0];
                if (one.Roads == null || one.Roads.Count != 2) return;
                Placed.Way a = one.Roads[0], b = one.Roads[1];
                if (a.Long + b.Long > 0f) Lift(one, a.Y + (b.Y - a.Y) * a.Long / (a.Long + b.Long));
                return;
            }
            float whole;
            List<KeyValuePair<Placed, float>> road = AlongRoad(all, out whole);
            if (road != null)
            {
                float from = road[0].Key.Y, to = road[road.Count - 1].Key.Y;
                for (int i = 1; i < road.Count - 1; i++) Lift(road[i].Key, from + (to - from) * road[i].Value / whole);
                return;
            }
            Placed first, last;
            if (!Farthest(all, out first, out last)) return;
            Slope(all, first.X, first.Y, first.Z, last.X, last.Y, last.Z);
            first.By = last.By = new Motion();
        }

        /// <summary>The slope that goes through two places. It goes on past them.</summary>
        public static void Slope(List<Placed> all, float aX, float aY, float aZ, float bX, float bY, float bZ)
        {
            double x = bX - aX, z = bZ - aZ, far = x * x + z * z;
            if (far < 1e-4) return;
            foreach (Placed p in all) Lift(p, (float)(aY + (bY - aY) * (((p.X - aX) * x + (p.Z - aZ) * z) / far)));
        }

        /// <summary>
        /// In a line between the two that are farthest from each other. The height goes evenly too, unless they follow the land.
        /// </summary>
        /// <param name="even">The same distance between all of them. If not, each goes straight in to the line.</param>
        public static void Line(List<Placed> all, bool even, bool follow)
        {
            Placed a, b;
            if (all.Count < 3 || !Farthest(all, out a, out b)) return;
            double x = b.X - a.X, z = b.Z - a.Z, far = x * x + z * z;
            List<KeyValuePair<Placed, double>> order = new List<KeyValuePair<Placed, double>>();
            foreach (Placed p in all) if (p != a && p != b) order.Add(new KeyValuePair<Placed, double>(p, ((p.X - a.X) * x + (p.Z - a.Z) * z) / far));
            order.Sort(delegate(KeyValuePair<Placed, double> p, KeyValuePair<Placed, double> q) { int c = p.Value.CompareTo(q.Value); return c != 0 ? c : p.Key.Id.CompareTo(q.Key.Id); });
            for (int i = 0; i < order.Count; i++)
            {
                Placed p = order[i].Key;
                double t = even ? (i + 1.0) / (order.Count + 1) : order[i].Value;
                p.By = new Motion((float)(a.X + x * t - p.X), follow ? 0f : (float)(a.Y + (b.Y - a.Y) * t - p.Y), (float)(a.Z + z * t - p.Z), 0f);
            }
        }

        /// <summary>Each one turns around itself.</summary>
        /// <param name="road">The angle is that of a road, which has no front. Then each takes the nearest of its two ways, and a house is not turned back to front.</param>
        public static void Face(List<Placed> all, float angle, bool road) { foreach (Placed p in all) if (p.Turns) p.By = new Motion(0f, 0f, 0f, Between(p.Angle, angle, road)); }

        public static void Chance(List<Placed> all, Random dice) { foreach (Placed p in all) if (p.Turns) p.By = new Motion(0f, 0f, 0f, (float)dice.NextDouble() * Turn); }

        /// <summary>How far all of them have to be turned as one, or null. The angle most of them have counts.</summary>
        public static float? Whole(List<Placed> all, float angle, bool road)
        {
            Dictionary<int, int> times = new Dictionary<int, int>();
            int most = 0;
            float own = 0f;
            foreach (Placed p in all)
            {
                if (!p.Turns) continue;
                // Half a degree is the same way. Move It asks for the same to the last digit.
                int key = (int)Math.Round(Between(0f, p.Angle, false) * 360.0 / Math.PI), n;
                if (key == -360) key = 360;
                times.TryGetValue(key, out n);
                times[key] = ++n;
                if (n > most) { most = n; own = p.Angle; }
            }
            if (most > 0) return Between(own, angle, road);
            Placed a, b;
            if (!Farthest(all, out a, out b)) return null;
            return Between((float)Math.Atan2(b.Z - a.Z, b.X - a.X), angle, true);
        }

        /// <summary>The shortest way from one angle to another.</summary>
        /// <param name="either">The opposite of the other one is just as good.</param>
        public static float Between(float from, float to, bool either)
        {
            double round = either ? Math.PI : Math.PI * 2, d = ((double)to - from) % round;
            if (d > round / 2) d -= round; else if (d < -round / 2) d += round;
            return Math.Abs(d) < 1e-6 ? 0f : (float)d;
        }

        /// <summary>
        /// The two that are farthest from each other, seen from above. Move It compares each with all the others, which is 50 million times for 10,000
        /// things, and with the height in it, so that two above each other can be chosen. Here only those along the edge are compared.
        /// </summary>
        public static bool Farthest(List<Placed> all, out Placed a, out Placed b)
        {
            a = b = null;
            List<Placed> edge = Edge(all);
            double most = 0.01;
            for (int i = 0; i < edge.Count; i++)
                for (int j = i + 1; j < edge.Count; j++)
                {
                    double x = edge[i].X - edge[j].X, z = edge[i].Z - edge[j].Z, far = x * x + z * z;
                    if (far <= most) continue;
                    most = far; a = edge[i]; b = edge[j];
                }
            return a != null;
        }

        private static double Side(Placed a, Placed b, Placed c) { return ((double)b.X - a.X) * ((double)c.Z - a.Z) - ((double)b.Z - a.Z) * ((double)c.X - a.X); }

        /// <summary>The ones a string around all of them would touch.</summary>
        private static List<Placed> Edge(List<Placed> all)
        {
            List<Placed> order = new List<Placed>(all);
            order.Sort(delegate(Placed p, Placed q) { int c = p.X.CompareTo(q.X); if (c == 0) c = p.Z.CompareTo(q.Z); return c != 0 ? c : p.Id.CompareTo(q.Id); });
            List<Placed> edge = new List<Placed>();
            for (int way = 0; way < 2; way++)
            {
                int first = edge.Count;
                foreach (Placed p in order)
                {
                    while (edge.Count - first >= 2 && Side(edge[edge.Count - 2], edge[edge.Count - 1], p) <= 0) edge.RemoveAt(edge.Count - 1);
                    edge.Add(p);
                }
                // The last one begins the way back.
                if (edge.Count > 0) edge.RemoveAt(edge.Count - 1);
                order.Reverse();
            }
            return edge.Count == 0 ? order : edge;
        }

        /// <summary>The nodes in the order of the road, and how far along it each of them is. Null when it is not one road with two ends.</summary>
        private static List<KeyValuePair<Placed, float>> AlongRoad(List<Placed> all, out float whole)
        {
            whole = 0f;
            Dictionary<uint, Placed> known = new Dictionary<uint, Placed>();
            foreach (Placed p in all) { if (p.Roads == null) return null; known[p.Id] = p; }
            Placed from = null;
            int ends = 0;
            foreach (Placed p in all)
            {
                int n = p.Roads.FindAll(delegate(Placed.Way w) { return known.ContainsKey(w.To); }).Count;
                if (n == 0 || n > 2) return null;
                if (n == 1) { ends++; if (from == null) from = p; }
            }
            if (ends != 2) return null;
            List<KeyValuePair<Placed, float>> order = new List<KeyValuePair<Placed, float>>();
            uint last = 0;
            for (Placed p = from; p != null && order.Count <= all.Count;)
            {
                order.Add(new KeyValuePair<Placed, float>(p, whole));
                Placed next = null;
                foreach (Placed.Way w in p.Roads) if (w.To != last && known.TryGetValue(w.To, out next)) { whole += w.Long; break; }
                last = p.Id;
                p = next;
            }
            // Some of them can be a ring by themselves.
            return order.Count == all.Count && whole > 0f ? order : null;
        }
    }
}
