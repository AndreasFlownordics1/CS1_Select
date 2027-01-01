using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace CS1Select
{
    /// <summary>What the mod remembers between cities, in a small text file. No Unity types.</summary>
    public class Settings
    {
        public const string NoKey = "None";
        public static readonly string[] WindowKeys = { "Ctrl+Shift+S", "Alt+S", "F7", NoKey }, PickKeys = { "Ctrl+Shift+X", "Alt+X", "F12", NoKey }, MoveKeys = { "M", "Ctrl+Shift+M", "Alt+M", NoKey }, UnderKeys = { "U", "Alt+U", NoKey };
        public const int Recents = 8;

        public string WindowKey = WindowKeys[0], PickKey = PickKeys[0], MoveKey = MoveKeys[0], UnderKey = UnderKeys[0];
        public bool ShowButton = true, KeepColor = true, FollowLand = true, Snap, Join = true, HasPosition, HasButtonPosition;
        public float WindowX, WindowY, ButtonX, ButtonY;
        public int Color = 0xB4552D;
        public readonly Filter Filter = new Filter();
        public readonly List<int> Recent = new List<int>();

        public void Remember(int color)
        {
            Recent.Remove(color);
            Recent.Insert(0, color);
            if (Recent.Count > Recents) Recent.RemoveRange(Recents, Recent.Count - Recents);
        }

        public static Settings Load(string file)
        {
            Settings s = new Settings();
            if (!File.Exists(file)) return s;
            foreach (string line in File.ReadAllLines(file))
            {
                int at = line.IndexOf('=');
                if (at > 0) s.Take(line.Substring(0, at).Trim(), line.Substring(at + 1).Trim());
            }
            return s;
        }

        private void Take(string name, string value)
        {
            switch (name)
            {
                case "WindowKey": if (Array.IndexOf(WindowKeys, value) >= 0) WindowKey = value; break;
                case "PickKey": if (Array.IndexOf(PickKeys, value) >= 0) PickKey = value; break;
                case "MoveKey": if (Array.IndexOf(MoveKeys, value) >= 0) MoveKey = value; break;
                case "UnderKey": if (Array.IndexOf(UnderKeys, value) >= 0) UnderKey = value; break;
                case "FollowLand": FollowLand = value != "False"; break;
                case "Snap": Snap = value == "True"; break;
                case "Join": Join = value != "False"; break;
                case "Filter": Filter.Wanted = Filter.Read(value); break;
                case "ShowButton": ShowButton = value != "False"; break;
                case "KeepColor": KeepColor = value != "False"; break;
                case "Window": HasPosition = Place(value, ref WindowX, ref WindowY); break;
                case "Button": HasButtonPosition = Place(value, ref ButtonX, ref ButtonY); break;
                case "Color": if (Shade.Read(value) >= 0) Color = Shade.Read(value); break;
                case "Recent":
                    Recent.Clear();
                    foreach (string c in value.Split(' ')) if (Shade.Read(c) >= 0 && !Recent.Contains(Shade.Read(c)) && Recent.Count < Recents) Recent.Add(Shade.Read(c));
                    break;
            }
        }

        private static bool Place(string value, ref float x, ref float y)
        {
            string[] p = value.Split(' ');
            float a, b;
            if (p.Length != 2 || !float.TryParse(p[0], NumberStyles.Float, CultureInfo.InvariantCulture, out a) || !float.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out b)) return false;
            if (float.IsNaN(a + b) || float.IsInfinity(a + b)) return false;
            x = a; y = b;
            return true;
        }

        public void Save(string file)
        {
            List<string> lines = new List<string>(new string[] { "WindowKey=" + WindowKey, "PickKey=" + PickKey, "MoveKey=" + MoveKey, "UnderKey=" + UnderKey, "FollowLand=" + FollowLand, "Snap=" + Snap, "Join=" + Join, "Filter=" + Filter.Write(Filter.Wanted), "ShowButton=" + ShowButton, "KeepColor=" + KeepColor, "Color=" + Shade.Write(Color),
                "Recent=" + string.Join(" ", Recent.ConvertAll<string>(Shade.Write).ToArray()) });
            if (HasPosition) lines.Add(string.Format(CultureInfo.InvariantCulture, "Window={0} {1}", WindowX, WindowY));
            if (HasButtonPosition) lines.Add(string.Format(CultureInfo.InvariantCulture, "Button={0} {1}", ButtonX, ButtonY));
            File.WriteAllLines(file, lines.ToArray());
        }
    }
}
