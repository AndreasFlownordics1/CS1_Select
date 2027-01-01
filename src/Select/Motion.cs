using System;
using System.Collections.Generic;

namespace CS1Select
{
    /// <summary>How far something is moved and turned. In metres and radians. No Unity types.</summary>
    public struct Motion
    {
        public float X, Y, Z;
        /// <summary>The way angles grow for buildings in the game.</summary>
        public float Angle;

        public Motion(float x, float y, float z, float angle) { X = x; Y = y; Z = z; Angle = angle; }

        public bool IsNone { get { return X == 0f && Y == 0f && Z == 0f && Angle == 0f; } }

        public Motion And(Motion more) { return new Motion(X + more.X, Y + more.Y, Z + more.Z, Angle + more.Angle); }

        /// <summary>Turns a place around the middle and moves it. The height is left to the caller.</summary>
        public void Take(float middleX, float middleZ, ref float x, ref float z)
        {
            if (Angle != 0f)
            {
                double c = Math.Cos(Angle), s = Math.Sin(Angle), dx = x - middleX, dz = z - middleZ;
                x = (float)(middleX + dx * c - dz * s);
                z = (float)(middleZ + dz * c + dx * s);
            }
            x += X;
            z += Z;
        }

        /// <summary>Turns a direction in the same way as the line from a to b has turned to become the one from c to d.</summary>
        public static void Follow(float abX, float abZ, float cdX, float cdZ, ref float x, ref float z)
        {
            double dot = (double)abX * cdX + (double)abZ * cdZ, cross = (double)abX * cdZ - (double)abZ * cdX, long_ = Math.Sqrt(dot * dot + cross * cross);
            if (long_ < 1e-6) return;
            double c = dot / long_, s = cross / long_, nx = x * c - z * s, nz = z * c + x * s;
            x = (float)nx;
            z = (float)nz;
        }
    }

    /// <summary>A line on the map that things are mirrored in.</summary>
    public struct Mirror
    {
        private readonly float _x, _z;
        /// <summary>The way the line goes, counted like the angles of buildings.</summary>
        public readonly float Angle;

        public Mirror(float aX, float aZ, float bX, float bZ) { _x = aX; _z = aZ; Angle = (float)Math.Atan2(bZ - aZ, bX - aX); }

        public void Take(ref float x, ref float z)
        {
            x -= _x; z -= _z;
            Way(ref x, ref z);
            x += _x; z += _z;
        }

        /// <summary>The same for a direction.</summary>
        public void Way(ref float x, ref float z)
        {
            double c = Math.Cos(2.0 * Angle), s = Math.Sin(2.0 * Angle), nx = x * c + z * s, nz = x * s - z * c;
            x = (float)nx;
            z = (float)nz;
        }

        /// <summary>A house cannot be turned inside out. It is turned so that its front looks the way it does in the mirror.</summary>
        public float Turned(float angle)
        {
            const double round = Math.PI * 2;
            return (float)(((2.0 * Angle - angle - Math.PI) % round + round) % round);
        }
    }

    /// <summary>The rectangle the player draws on the land. It lies along the sides of the screen, however the camera is turned.</summary>
    public struct Box
    {
        private readonly float _x, _z, _rightX, _rightZ, _wide, _deep;
        public readonly bool Any;

        /// <param name="turn">Where the camera looks, in radians from north and towards east.</param>
        public Box(float fromX, float fromZ, float toX, float toZ, float turn)
        {
            _x = fromX; _z = fromZ;
            _rightX = (float)Math.Cos(turn); _rightZ = -(float)Math.Sin(turn);
            float dx = toX - fromX, dz = toZ - fromZ;
            _wide = dx * _rightX + dz * _rightZ;
            _deep = -dx * _rightZ + dz * _rightX;
            Any = _wide != 0f && _deep != 0f;
        }

        public bool Has(float x, float z)
        {
            float dx = x - _x, dz = z - _z, w = dx * _rightX + dz * _rightZ, d = -dx * _rightZ + dz * _rightX;
            return Any && (_wide > 0f ? w >= 0f && w <= _wide : w <= 0f && w >= _wide) && (_deep > 0f ? d >= 0f && d <= _deep : d <= 0f && d >= _deep);
        }

        /// <summary>The corners in order around it, from 0 to 3.</summary>
        public void Corner(int which, out float x, out float z)
        {
            float w = which == 1 || which == 2 ? _wide : 0f, d = which >= 2 ? _deep : 0f;
            x = _x + w * _rightX - d * _rightZ;
            z = _z + w * _rightZ + d * _rightX;
        }

        public void Around(out float minX, out float minZ, out float maxX, out float maxZ)
        {
            minX = minZ = float.MaxValue; maxX = maxZ = float.MinValue;
            for (int i = 0; i < 4; i++)
            {
                float x, z;
                Corner(i, out x, out z);
                minX = Math.Min(minX, x); minZ = Math.Min(minZ, z); maxX = Math.Max(maxX, x); maxZ = Math.Max(maxZ, z);
            }
        }
    }

    /// <summary>
    /// The parts of the map where something has changed, in squares of 64 m as the game has them. A few things far from each other give a few
    /// small pieces, and not one that covers the whole city.
    /// </summary>
    public class Squares
    {
        public const int Count = 270, Size = 64, Longest = 8;
        private readonly HashSet<int> _all = new HashSet<int>();

        public struct Piece { public float MinX, MinZ, MaxX, MaxZ; }

        public bool Any { get { return _all.Count > 0; } }

        public static int At(float metres) { return Math.Max(0, Math.Min(Count - 1, (int)(metres / Size + Count / 2))); }

        public void Add(float minX, float minZ, float maxX, float maxZ)
        {
            if (float.IsNaN(minX + minZ + maxX + maxZ)) return;
            for (int z = At(minZ); z <= At(maxZ); z++) for (int x = At(minX); x <= At(maxX); x++) _all.Add(z * Count + x);
        }

        public void Clear() { _all.Clear(); }

        /// <summary>Takes the squares out, joined to rectangles that do not overlap.</summary>
        public List<Piece> Take()
        {
            List<int> order = new List<int>(_all);
            order.Sort();
            List<Piece> pieces = new List<Piece>();
            foreach (int first in order)
            {
                if (!_all.Contains(first)) continue;
                int x = first % Count, z = first / Count, wide = 1, deep = 1;
                while (wide < Longest && x + wide < Count && _all.Contains(first + wide)) wide++;
                while (deep < Longest && z + deep < Count && Row(first + deep * Count, wide)) deep++;
                for (int j = 0; j < deep; j++) for (int i = 0; i < wide; i++) _all.Remove(first + j * Count + i);
                pieces.Add(new Piece { MinX = (x - Count / 2) * Size, MinZ = (z - Count / 2) * Size, MaxX = (x + wide - Count / 2) * Size, MaxZ = (z + deep - Count / 2) * Size });
            }
            _all.Clear();
            return pieces;
        }

        private bool Row(int from, int wide)
        {
            for (int i = 0; i < wide; i++) if (!_all.Contains(from + i)) return false;
            return true;
        }
    }
}
