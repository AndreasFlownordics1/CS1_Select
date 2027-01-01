using ColossalFramework.Math;
using UnityEngine;

namespace CS1Select
{
    /// <summary>
    /// A road held in the hand. The game bends a road around a point that lies outside it, and the road itself goes less than half as far as that
    /// point. Move It moves the point with the mouse, so the road falls behind the hand and is lost. Here the point goes so much farther that the
    /// road comes along. Everything is seen from above.
    /// </summary>
    public class Grab
    {
        /// <summary>Close to its ends a road hardly moves, however far away the point is.</summary>
        private const float Outer = 0.25f;
        /// <summary>How near the ends the point can come on the line between them.</summary>
        private const float Inner = 0.35f;
        private readonly Vector3 _a, _bend, _way;
        private readonly float _length, _times;

        /// <param name="a">One end, and d the other.</param>
        /// <param name="bend">The point it bends around at the start.</param>
        /// <param name="hand">Where the player took hold of it.</param>
        public Grab(Vector3 a, Vector3 d, Vector3 bend, Vector3 hand)
        {
            _a = Flat(a); _bend = Flat(bend);
            _way = Flat(d - a);
            _length = _way.magnitude;
            if (_length > 0f) _way /= _length;
            float t = _length > 0f ? Mathf.Clamp(Vector3.Dot(Flat(hand) - _a, _way) / _length, Outer, 1f - Outer) : 0.5f;
            // The game puts both handles of the curve six tenths of the way out to the point, and they count this much in the place t. For a road
            // with the same bend at both ends this is exact, however large the bend is. For others it is close.
            _times = 1f / (3f * t * (1f - t) * 0.6f);
        }

        private static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

        /// <summary>
        /// The way out to the point one end of a road points at, halfway along the road. The two ends each have their own. The place where their
        /// lines meet cannot be used: when a road is almost straight it can lie right at one of its ends, and a small pull then turns that end all
        /// the way around while the rest of the road stays behind. Move It has this too.
        /// </summary>
        /// <param name="way">The way the road leaves this end.</param>
        /// <param name="line">From this end to the other.</param>
        public static Vector3 Out(Vector3 way, Vector3 line)
        {
            way = Flat(way); line = Flat(line);
            float length = line.magnitude;
            if (length < 0.01f || way.sqrMagnitude < 1e-6f) return line * 0.5f;
            way.Normalize();
            // One that leaves it to the side, or backwards, never comes halfway.
            return way * (length * 0.5f / Mathf.Max(0.5f, Vector3.Dot(way, line) / length));
        }

        /// <summary>One point for both ends, in the middle between their own.</summary>
        public static Vector3 Middle(Vector3 a, Vector3 start, Vector3 d, Vector3 end) { return (a + Out(start, d - a) + d + Out(end, a - d)) * 0.5f; }

        /// <summary>How far the point has to go when the mouse has gone this far.</summary>
        public Motion To(Motion hand)
        {
            if (_length < 1f || (hand.X == 0f && hand.Z == 0f)) return hand;
            Vector3 by = new Vector3(hand.X, 0f, hand.Z), out_ = new Vector3(-_way.z, 0f, _way.x);
            float along = Vector3.Dot(by, _way), side = Vector3.Dot(by, out_) * _times, start = Vector3.Dot(_bend - _a, _way), off = Mathf.Abs(Vector3.Dot(_bend - _a, out_) + side);
            // It can be beyond one of the ends when it is out at the side, and that makes a hook. On the line itself the road would turn back
            // through its own end.
            along = Mathf.Clamp(start + along, Mathf.Min(start, _length * Inner - off), Mathf.Max(start, _length * (1f - Inner) + off)) - start;
            by = _way * along + out_ * side;
            return new Motion(by.x, hand.Y, by.z, hand.Angle);
        }
    }
}
