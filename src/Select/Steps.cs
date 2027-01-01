using System;
using System.Collections.Generic;

namespace CS1Select
{
    /// <summary>One thing the player has done that can be taken back. No Unity types.</summary>
    public interface IStep
    {
        /// <summary>For the list in the window, such as "Move 12 things".</summary>
        string What { get; }
        bool Done { get; }
        void Do();
        void Undo();
        /// <summary>Something has another number now. One that is not in the city has a number that nothing else can have.</summary>
        /// <param name="now">From old to new, as the game writes a number together with what kind of thing it is.</param>
        void Swap(Dictionary<uint, uint> now);
    }

    /// <summary>One change of colors.</summary>
    public class Step : IStep
    {
        private readonly Store _store;
        private readonly uint[] _ids;
        private readonly int[] _before, _after;
        /// <summary>The prop is gone. Its number can belong to another one now.</summary>
        private readonly bool[] _gone;

        public bool Done { get; private set; }
        public string What { get { return string.Format(Text.DidPaint, Text.Count(_ids.Length, Text.OneProp, Text.ManyProps)); } }

        public Step(Store store, ICollection<uint> ids)
        {
            _store = store;
            _ids = new uint[ids.Count];
            ids.CopyTo(_ids, 0);
            _before = Array.ConvertAll(_ids, delegate(uint id) { return store[id]; });
            _after = (int[])_before.Clone();
            _gone = new bool[_ids.Length];
        }

        public uint[] Ids { get { return _ids; } }

        public bool Changes
        {
            get
            {
                for (int i = 0; i < _ids.Length; i++) if (_after[i] != _before[i]) return true;
                return false;
            }
        }

        /// <summary>Gives all of them this color, or their own.</summary>
        public void Paint(int color)
        {
            for (int i = 0; i < _after.Length; i++) _after[i] = color;
            Do();
        }

        public void Do() { Put(_after); Done = true; }
        public void Undo() { Put(_before); Done = false; }

        private void Put(int[] colors) { for (int i = 0; i < _ids.Length; i++) if (!_gone[i]) _store[_ids[i]] = colors[i]; }

        public void Forget(uint id) { for (int i = 0; i < _ids.Length; i++) if (_ids[i] == id) _gone[i] = true; }

        /// <summary>How the game writes the number of a prop, when it has to be told from other things.</summary>
        public const uint Prop = 10u << 24;

        public void Swap(Dictionary<uint, uint> now)
        {
            for (int i = 0; i < _ids.Length; i++)
            {
                uint to;
                // Outside the city it has a longer number, and the list of colors has no place for that.
                if (!_gone[i] && now.TryGetValue(_ids[i] < 1u << 24 ? _ids[i] | Prop : _ids[i], out to)) _ids[i] = to >> 24 == Prop >> 24 ? to & 0xFFFFFF : to;
            }
        }

        /// <summary>A prop that was deleted has come back, with another number.</summary>
        public void Replace(uint old, uint now) { for (int i = 0; i < _ids.Length; i++) if (_ids[i] == old && _gone[i]) { _ids[i] = now; _gone[i] = false; } }
    }

    /// <summary>What the player has done, the newest at the end. The game's simulation deletes props while the player paints, so it is locked.</summary>
    public class Steps
    {
        public const int Most = 100;
        private readonly List<IStep> _all = new List<IStep>();

        /// <summary>What had been taken back can no longer be done again.</summary>
        public void Add(IStep s)
        {
            lock (_all)
            {
                _all.RemoveRange(After, _all.Count - After);
                _all.Add(s);
                if (_all.Count > Most) _all.RemoveAt(0);
            }
        }

        /// <summary>More has come of a change than was known when it was made.</summary>
        /// <returns>False when it is not in the list any more, or has been taken back.</returns>
        public bool Replace(IStep old, IStep now)
        {
            lock (_all)
            {
                int i = _all.IndexOf(old);
                if (i < 0 || !old.Done) return false;
                _all[i] = now;
                return true;
            }
        }

        /// <summary>The place after the newest one that has not been taken back.</summary>
        private int After { get { return _all.FindLastIndex(delegate(IStep s) { return s.Done; }) + 1; } }

        /// <summary>The newest one that has not been taken back, or null.</summary>
        public IStep Last { get { lock (_all) return After == 0 ? null : _all[After - 1]; } }

        /// <summary>The one that can be done again, or null.</summary>
        public IStep Next { get { lock (_all) return After == _all.Count ? null : _all[After]; } }

        /// <summary>The newest first.</summary>
        public List<IStep> List { get { lock (_all) { List<IStep> l = new List<IStep>(_all); l.Reverse(); return l; } } }

        public void Forget(uint prop) { lock (_all) foreach (IStep s in _all) { Step c = s as Step; if (c != null) c.Forget(prop); } }

        public void Swap(Dictionary<uint, uint> now) { lock (_all) foreach (IStep s in _all) s.Swap(now); }

        public void Clear() { lock (_all) _all.Clear(); }
    }
}
