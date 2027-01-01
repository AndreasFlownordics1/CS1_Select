using System;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace CS1Select
{
    /// <summary>
    /// How fast a large selection is moved in the player's own city. No test has a city of that size. Each large drag gives a line in a small text
    /// file beside the settings, with numbers only.
    /// </summary>
    public class Speed
    {
        /// <summary>The smallest number of things that is written down, and the seconds after it that are looked at.</summary>
        public const int Least = 100;
        private const float After = 3f;
        private const long Largest = 200000;

        private float _usual;
        private MoveStep _step;
        private int _things, _pictures;
        private float _seconds, _longest, _later, _until;

        public static string FilePath { get { return Path.Combine(Path.GetDirectoryName(Mod.FilePath), "CS1_Select_Speed.txt"); } }

        /// <summary>In every picture while the tool is in use.</summary>
        /// <param name="now">What is being moved, or null.</param>
        public void Tick(MoveStep now)
        {
            float took = Time.unscaledDeltaTime;
            if (now != null && now != _step)
            {
                End();
                if (now.Ids.Length < Least) return;
                _step = now; _things = now.Ids.Length;
                _pictures = 0;
                _seconds = _longest = _later = 0f;
                _until = float.MaxValue;
                // This picture was before it.
                return;
            }
            if (_step == null) { _usual = _usual == 0f ? took : Mathf.Lerp(_usual, took, 0.05f); return; }
            if (now != null) { _pictures++; _seconds += took; _longest = Mathf.Max(_longest, took); return; }
            if (_until == float.MaxValue) _until = Time.realtimeSinceStartup + After;
            _later = Mathf.Max(_later, took);
            if (Time.realtimeSinceStartup > _until) End();
        }

        /// <summary>Writes what is known.</summary>
        public void End()
        {
            MoveStep s = _step;
            _step = null;
            if (s == null || _pictures == 0) return;
#if !WORKSHOP
            // Only for the one who makes the mod. Nobody else gets the file.
            string line = string.Format(CultureInfo.InvariantCulture, "{0:yyyy-MM-dd HH:mm}  {1} things. Remembered in {2:0.0} ms. {3} moves in {4:0.0} s, {5:0.0} ms each and {6:0.0} the longest. The land {7:0.0} ms. A picture took {8:0.0} ms before, {9:0.0} on the way and {10:0} the longest, and {11:0} the longest in the {12:0} s after.",
                DateTime.Now, _things, s.LookTime, s.Moves, _seconds, s.Moves == 0 ? 0.0 : s.MoveTime / s.Moves, s.LongestMove, s.LandTime, _usual * 1000f, _seconds / _pictures * 1000f, _longest * 1000f, _later * 1000f, After);
            try
            {
                if (File.Exists(FilePath) && new FileInfo(FilePath).Length > Largest) return;
                File.AppendAllText(FilePath, line + Environment.NewLine);
            }
            catch (Exception e) { Mod.Log("The speed could not be written down. " + e.Message); }
#endif
        }
    }
}
