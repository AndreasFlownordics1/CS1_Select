using System;
using System.Globalization;

namespace CS1Select
{
    /// <summary>A color as one number, 0xRRGGBB, and as hue, saturation and brightness from 0 to 1. No Unity types.</summary>
    public static class Shade
    {
        /// <summary>No color of its own.</summary>
        public const int None = -1;

        public static int Of(int r, int g, int b) { return r << 16 | g << 8 | b; }
        public static int Red(int c) { return c >> 16 & 255; }
        public static int Green(int c) { return c >> 8 & 255; }
        public static int Blue(int c) { return c & 255; }

        public static string Write(int c) { return c.ToString("X6", CultureInfo.InvariantCulture); }

        /// <summary>Reads 8A5C2E, #8a5c2e and the short form 85B. None when it is not a color.</summary>
        public static int Read(string text)
        {
            if (text == null) return None;
            text = text.Trim().TrimStart('#');
            if (text.Length == 3) text = new string(new char[] { text[0], text[0], text[1], text[1], text[2], text[2] });
            int c;
            return text.Length == 6 && int.TryParse(text, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out c) ? c : None;
        }

        public static int FromHue(float h, float s, float v)
        {
            h = (h - (float)Math.Floor(h)) * 6f;
            int part = (int)h;
            float f = h - part, p = v * (1 - s), q = v * (1 - s * f), t = v * (1 - s * (1 - f));
            switch (part)
            {
                case 0: return Whole(v, t, p);
                case 1: return Whole(q, v, p);
                case 2: return Whole(p, v, t);
                case 3: return Whole(p, q, v);
                case 4: return Whole(t, p, v);
                default: return Whole(v, p, q);
            }
        }

        private static int Whole(float r, float g, float b) { return Of(Byte(r), Byte(g), Byte(b)); }
        private static int Byte(float x) { return Math.Max(0, Math.Min(255, (int)(x * 255f + 0.5f))); }

        /// <summary>A grey color has no hue, and black has no saturation. Then the ones given are kept, so the sliders stay where they are.</summary>
        public static void ToHue(int c, ref float h, ref float s, out float v)
        {
            float r = Red(c) / 255f, g = Green(c) / 255f, b = Blue(c) / 255f, max = Math.Max(r, Math.Max(g, b)), d = max - Math.Min(r, Math.Min(g, b));
            v = max;
            if (max > 0) s = d / max;
            if (d <= 0) return;
            float x = max == r ? (g - b) / d : max == g ? 2 + (b - r) / d : 4 + (r - g) / d;
            h = (x < 0 ? x + 6 : x) / 6f;
        }
    }
}
