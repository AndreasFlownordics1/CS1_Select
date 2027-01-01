using System;
using System.Collections.Generic;
using UnityEngine;

namespace CS1Select
{
    /// <summary>
    /// Whether an asset has a part that takes a color. The green part of its second picture tells where the color is left out, and in some
    /// assets that is everywhere. Main thread only.
    /// </summary>
    public static class Paintable
    {
        private const int Side = 64;
        /// <summary>So much green, of 255, that the color cannot be seen.</summary>
        private const int LeftOut = 246;
        private static readonly Dictionary<PropInfo, bool> Known = new Dictionary<PropInfo, bool>();

        public static void Forget() { Known.Clear(); }

        public static bool Is(PropInfo info)
        {
            if ((object)info == null) return true;
            bool yes;
            if (Known.TryGetValue(info, out yes)) return yes;
            try { yes = Look(info.m_material); }
            catch (Exception e) { yes = true; Mod.Log("The picture of " + info.name + " could not be read. " + e.Message); }
            Known.Add(info, yes);
            return yes;
        }

        /// <summary>The graphics card makes a small copy, because it is often the only one that can read the picture.</summary>
        private static bool Look(Material material)
        {
            Texture picture = material != null && material.HasProperty("_ACIMap") ? material.GetTexture("_ACIMap") : null;
            if (picture == null) return true;
            RenderTexture before = RenderTexture.active, small = RenderTexture.GetTemporary(Side, Side, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            Texture2D copy = new Texture2D(Side, Side, TextureFormat.ARGB32, false, true);
            try
            {
                Graphics.Blit(picture, small);
                RenderTexture.active = small;
                copy.ReadPixels(new Rect(0f, 0f, Side, Side), 0, 0, false);
                return Array.Exists(copy.GetPixels32(), delegate(Color32 dot) { return dot.g < LeftOut; });
            }
            finally
            {
                RenderTexture.active = before;
                RenderTexture.ReleaseTemporary(small);
                UnityEngine.Object.Destroy(copy);
            }
        }
    }
}
