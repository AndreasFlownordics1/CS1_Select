using System;
using System.Collections.Generic;

namespace CS1Select
{
    /// <summary>
    /// Work in several parts, one after the other. Some have to run in the simulation, and some in the thread that draws: other mods are used to
    /// being asked there. No part begins before the one in front of it is done.
    /// </summary>
    public static class Work
    {
        private class Part { public bool Draws; public Action What; public volatile bool Done; }

        private static readonly Queue<Part> Parts = new Queue<Part>();
        private static Part _now;

        /// <summary>Asked for by the thread that draws, like everything here.</summary>
        public static bool Busy { get { return Parts.Count > 0 || (_now != null && !_now.Done); } }

        public static void Simulation(Action what) { Parts.Enqueue(new Part { What = what }); }
        public static void Drawing(Action what) { Parts.Enqueue(new Part { Draws = true, What = what }); }

        /// <summary>In every frame.</summary>
        public static void Tick()
        {
            while (_now == null || _now.Done)
            {
                _now = null;
                if (Parts.Count == 0) return;
                Part p = _now = Parts.Dequeue();
                if (p.Draws) { try { p.What(); } finally { p.Done = true; } }
                else SimulationManager.instance.AddAction(delegate { try { Names.Again(); p.What(); } catch (Exception e) { Mod.Fail("Something failed in the simulation.", e); } finally { p.Done = true; } });
            }
        }

        /// <summary>When the city closes.</summary>
        public static void Stop() { Names.Forget(); Parts.Clear(); _now = null; }
    }
}
