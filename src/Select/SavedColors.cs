using System;
using System.IO;

namespace CS1Select
{
    /// <summary>
    /// How the colors are kept in a city: our own way, and the way of Prop Painter. No Unity types.
    /// </summary>
    public static class SavedColors
    {
        public const string Key = "CS1_Select.Colors", OldKey = "PropPainter";
        private const uint Mark = 0x31435343;
        private const int OldRoom = 65536;

        /// <summary>One prop: its number, a number made from the name of its asset, and its color.</summary>
        public struct Entry { public uint Id, Asset; public int Color; }

        public class Read
        {
            public Entry[] Entries = new Entry[0];
            /// <summary>What the list of Prop Painter added up to when ours was written.</summary>
            public uint OldSum;
        }

        /// <param name="asset">Gives the number for the asset of a prop. 0 when nobody knows.</param>
        public static byte[] Write(Store store, Func<uint, uint> asset, uint oldSum)
        {
            using (MemoryStream m = new MemoryStream())
            using (BinaryWriter w = new BinaryWriter(m))
            {
                w.Write(Mark);
                w.Write((byte)1);
                w.Write(oldSum);
                int count = store.Count, written = 0;
                w.Write(count);
                for (uint id = 0; id < store.Room && written < count; id++)
                {
                    int c = store[id];
                    if (c < 0) continue;
                    w.Write(id); w.Write(asset(id));
                    w.Write((byte)Shade.Red(c)); w.Write((byte)Shade.Green(c)); w.Write((byte)Shade.Blue(c));
                    written++;
                }
                // The player can change a color while the city is being saved. The number at the front must be right all the same.
                if (written != count) { m.Position = 9; w.Write(written); }
                w.Flush();
                return m.ToArray();
            }
        }

        /// <summary>Throws FormatException when it is damaged or made by a later version.</summary>
        public static Read Parse(byte[] data)
        {
            const int head = 13, each = 11;
            if (data == null || data.Length < head) throw new FormatException("The list of colors is too short.");
            using (BinaryReader r = new BinaryReader(new MemoryStream(data)))
            {
                if (r.ReadUInt32() != Mark) throw new FormatException("This is not a list of colors.");
                int version = r.ReadByte();
                if (version != 1) throw new FormatException("The colors were saved by a later version of the mod (" + version + ").");
                Read all = new Read();
                all.OldSum = r.ReadUInt32();
                int count = r.ReadInt32();
                if (count < 0 || (long)count * each != data.Length - head) throw new FormatException("The list of colors has the wrong length.");
                all.Entries = new Entry[count];
                for (int i = 0; i < count; i++)
                {
                    Entry e = new Entry();
                    e.Id = r.ReadUInt32(); e.Asset = r.ReadUInt32();
                    int red = r.ReadByte(), green = r.ReadByte(), blue = r.ReadByte();
                    e.Color = Shade.Of(red, green, blue);
                    all.Entries[i] = e;
                }
                return all;
            }
        }

        // Prop Painter keeps four bytes for each prop: how solid it is, red, green and blue. In front of them the game has written which mod
        // they belong to. That part is never touched, so Prop Painter can still read the list.

        public static bool IsOld(byte[] data)
        {
            int at = data == null ? -1 : data.Length - 4 * OldRoom;
            return at >= 3 && data[at - 3] == 1 && data[at - 2] == 0 && data[at - 1] == 0;
        }

        /// <summary>
        /// The color of a prop there, or none. Prop Painter also writes down the color a prop has by itself once it has been in the picture,
        /// so not all of these were chosen by the player.
        /// </summary>
        public static int OldColor(byte[] data, uint id)
        {
            int at = data.Length - 4 * OldRoom + 4 * (int)id;
            return id >= OldRoom || data[at] == 1 || data[at + 1] == 0 || data[at + 2] == 0 || data[at + 3] == 0 ? Shade.None : Shade.Of(data[at + 1], data[at + 2], data[at + 3]);
        }

        /// <summary>The same list with our colors in it.</summary>
        public static byte[] WriteOld(byte[] like, Store store)
        {
            byte[] data = (byte[])like.Clone();
            int at = data.Length - 4 * OldRoom;
            for (uint id = 0; id < OldRoom; id++, at += 4)
            {
                int c = store[id];
                data[at] = c < 0 ? (byte)1 : (byte)255;
                // Prop Painter forgets a color with a 0 in it, so it gets the nearest one.
                data[at + 1] = c < 0 ? (byte)0 : (byte)Math.Max(1, Shade.Red(c));
                data[at + 2] = c < 0 ? (byte)0 : (byte)Math.Max(1, Shade.Green(c));
                data[at + 3] = c < 0 ? (byte)0 : (byte)Math.Max(1, Shade.Blue(c));
            }
            return data;
        }

        /// <summary>A number that changes when the data does, and never 0. The same on every computer.</summary>
        public static uint Sum(byte[] data)
        {
            uint h = 2166136261u;
            foreach (byte b in data) h = unchecked((h ^ b) * 16777619u);
            return h == 0 ? 1 : h;
        }

        public static uint Sum(string text)
        {
            uint h = 2166136261u;
            foreach (char c in text) h = unchecked((h ^ c) * 16777619u);
            return h == 0 ? 1 : h;
        }
    }
}
