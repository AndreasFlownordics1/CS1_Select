using System;
using System.Collections.Generic;
using System.Reflection;
using ColossalFramework.Math;

namespace CS1Select
{
    /// <summary>
    /// The game gives everything a number, and draws from the ones that are free. The size of a tree and the color of a house are counted out from
    /// it, so with another number they come back looking different. That is what happens with Move It. Here the old number is put where the game
    /// will draw, if it is still free. When it is not, the game gives another one, and all that happens is that the looks change.
    /// </summary>
    public static class Numbers
    {
        private static readonly Dictionary<Type, FieldInfo[]> Fields = new Dictionary<Type, FieldInfo[]>();

        /// <param name="list">The game's list of them, such as PropManager.m_props.</param>
        /// <returns>What to draw with.</returns>
        public static Randomizer For(object list, uint number)
        {
            Randomizer dice = new Randomizer(number);
            FieldInfo[] f;
            Type t = list.GetType();
            if (!Fields.TryGetValue(t, out f))
            {
                const BindingFlags own = BindingFlags.Instance | BindingFlags.NonPublic;
                Fields[t] = f = new FieldInfo[] { t.GetField("m_unusedItems", own), t.GetField("m_unusedCount", own) };
            }
            if (number == 0 || f[0] == null || f[1] == null) return dice;
            uint free = (uint)f[1].GetValue(list);
            if (free == 0) return dice;
            // It is a struct, so this is a throw that does not count.
            Randomizer trial = dice;
            int drawn = trial.Int32(free), last = (int)free - 1;
            ushort[] small = f[0].GetValue(list) as ushort[];
            if (small != null) { for (int i = last; i >= 0; i--) if (small[i] == number) { Put(small, i, drawn, last); break; } }
            else
            {
                uint[] large = f[0].GetValue(list) as uint[];
                if (large != null) for (int i = last; i >= 0; i--) if (large[i] == number) { Put(large, i, drawn, last); break; }
            }
            return dice;
        }

        /// <summary>
        /// The newest free ones are last, and the search begins there. The game moves the last one to the place it has drawn from. So the one that
        /// was there has to be last first, or one of the newest would end up deep in the list, and the next search would be long.
        /// </summary>
        private static void Put<T>(T[] all, int found, int drawn, int last)
        {
            // It lies there already. Moving it would write it twice, and another number would be lost to the game.
            if (found == drawn) return;
            T number = all[found], deep = all[drawn];
            all[found] = all[last];
            if (drawn != last) all[last] = deep;
            all[drawn] = number;
        }
    }
}
