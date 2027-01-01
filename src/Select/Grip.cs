using System;
using ColossalFramework.UI;
using UnityEngine;

namespace CS1Select
{
    /// <summary>
    /// The part of a window that moves it. The game's own one moves a window in units of the game's interface, and when it is let go it moves
    /// everything in the window to them too. On most screens they are not whole pixels, and then neither lines nor text are sharp.
    /// </summary>
    public class Grip : UIDragHandle
    {
        public Action Dropped;
        private Vector3 _mouse, _from;

        protected override void OnMouseDown(UIMouseEventParameter p)
        {
            base.OnMouseDown(p);
            _mouse = Input.mousePosition;
            _from = target.transform.position;
        }

        protected override void OnMouseMove(UIMouseEventParameter p)
        {
            p.Use();
            if ((p.buttons & UIMouseButton.Left) == 0) return;
            // The mouse is always on a whole pixel, so the window stays on them.
            Camera camera = GetUIView().uiCamera;
            target.transform.position = _from + camera.ScreenToWorldPoint(Input.mousePosition) - camera.ScreenToWorldPoint(_mouse);
        }

        protected override void OnMouseUp(UIMouseEventParameter p) { p.Use(); Dropped(); }
    }
}
