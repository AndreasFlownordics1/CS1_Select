using System;

namespace CS1Select
{
    /// <summary>
    /// The colors the player has given to props, by the numbers of the props. It is read for every prop in every picture, so it is a plain list
    /// with room for all of them. No Unity types.
    /// </summary>
    public class Store
    {
        /// <summary>0 for none, or else the color with the highest bit set. One number each, so another thread never sees half a change.</summary>
        private readonly uint[] _all;
        private const uint Set = 0x80000000u;

        public Store(int room) { _all = new uint[room]; }

        public int Room { get { return _all.Length; } }

        public int this[uint id]
        {
            get
            {
                if (id >= _all.Length) return Shade.None;
                uint c = _all[id];
                return c == 0 ? Shade.None : (int)(c & 0xFFFFFF);
            }
            set { if (id != 0 && id < _all.Length) _all[id] = value < 0 ? 0 : (uint)value | Set; }
        }

        public int Count
        {
            get
            {
                int n = 0;
                foreach (uint c in _all) if (c != 0) n++;
                return n;
            }
        }

        public void Clear() { Array.Clear(_all, 0, _all.Length); }
    }
}
