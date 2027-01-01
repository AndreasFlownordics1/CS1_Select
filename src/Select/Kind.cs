using System;
using System.Collections.Generic;

namespace CS1Select
{
    /// <summary>The kinds of things the player can choose between. No Unity types.</summary>
    [Flags]
    public enum Kind
    {
        None = 0,
        Buildings = 1, Props = 2, Decals = 4, Trees = 8, Surfaces = 16, Segments = 32, Nodes = 64,
        Roads = 128, Tracks = 256, Paths = 512, Fences = 1024, Power = 2048, Others = 4096,
        Networks = Roads | Tracks | Paths | Fences | Power | Others,
        /// <summary>Those of the mod Procedural Objects.</summary>
        Objects = 8192,
        All = 16383
    }

    /// <summary>What can be selected now.</summary>
    public class Filter
    {
        /// <summary>The order of the buttons.</summary>
        public static readonly Kind[] Order = { Kind.Buildings, Kind.Props, Kind.Decals, Kind.Trees, Kind.Segments, Kind.Nodes, Kind.Surfaces, Kind.Objects, Kind.Roads, Kind.Tracks, Kind.Paths, Kind.Fences, Kind.Power, Kind.Others };

        public Kind Wanted = Kind.All;

        /// <param name="kind">One kind, and for a road or a node also what sort of network it is.</param>
        public bool Lets(Kind kind)
        {
            Kind net = kind & Kind.Networks, thing = kind & ~Kind.Networks;
            return (Wanted & thing) != 0 && (net == 0 || (Wanted & net) != 0);
        }

        public bool Has(Kind kind) { return (Wanted & kind) != 0; }
        public void Turn(Kind kind) { Wanted ^= kind; }

        /// <summary>
        /// Only this one, or everything when it was the only one already. A sort of network is found in roads and nodes, so those are then the only
        /// things, as far as the player had them on.
        /// </summary>
        public void Only(Kind kind)
        {
            const Kind parts = Kind.Segments | Kind.Nodes;
            Kind things = Wanted & ~Kind.Networks, nets = Wanted & Kind.Networks;
            if ((kind & Kind.Networks) != 0)
            {
                nets = kind;
                things &= parts;
                if (things == 0) things = parts;
            }
            else
            {
                things = kind;
                // Otherwise there would be nothing at all to select.
                if ((kind & parts) != 0 && nets == 0) nets = Kind.Networks;
            }
            Wanted = Wanted == (things | nets) ? Kind.All : things | nets;
        }

        private const double Quick = 0.4;
        private Kind _last, _before;
        private double _at = double.MinValue;

        /// <summary>A click turns one on or off, and a quick second one makes it the only one.</summary>
        /// <param name="now">In seconds.</param>
        public void Click(Kind kind, bool only, double now)
        {
            if (!only && kind == _last && now - _at < Quick) { Wanted = _before; only = true; }
            _last = only ? Kind.None : kind;
            _at = now;
            _before = Wanted;
            if (only) Only(kind); else Turn(kind);
        }

        /// <summary>A file from before there were objects does not say anything about them, so they are only off when it says so.</summary>
        private const string NoObjects = "NoObjects";

        public static Kind Read(string text)
        {
            Kind all = Array.IndexOf(text.Split(' '), NoObjects) >= 0 ? Kind.None : Kind.Objects;
            foreach (string name in text.Split(' '))
            {
                int at = Array.FindIndex(Order, delegate(Kind k) { return k.ToString() == name; });
                if (at >= 0) all |= Order[at];
            }
            return all;
        }

        public static string Write(Kind kinds)
        {
            List<string> names = new List<string>();
            foreach (Kind k in Order) if ((kinds & k) != 0) names.Add(k.ToString());
            if ((kinds & Kind.Objects) == 0) names.Add(NoObjects);
            return string.Join(" ", names.ToArray());
        }
    }
}
