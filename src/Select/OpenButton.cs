using System;
using ColossalFramework.UI;
using UnityEngine;

namespace CS1Select
{
    /// <summary>The small button that is always there. It opens the window and can be dragged to another place.</summary>
    public class OpenButton
    {
        public const string RootName = "CS1_Select_Open";
        private const float Wide = 78, High = 32, FromRight = 622, FromTop = 16;
        /// <summary>In screen pixels. A click is seldom quite still.</summary>
        private const float Still = 8f;

        private readonly Controller _controller;
        private readonly UiKit _kit;
        private readonly UIButton _button;
        private bool _held, _dragged;
        private Vector3 _dragFrom, _dragStart;

        public OpenButton(Controller controller)
        {
            _controller = controller;
            _kit = new UiKit(1f, UiKit.Box, UiKit.Logo);
            _button = _kit.Root<UIButton>(RootName, Wide, High);
            _kit.Style(_button, Text.Title, 13);
            _button.normalBgSprite = _button.hoveredBgSprite = _button.pressedBgSprite = _button.focusedBgSprite = UiKit.Box;
            _button.color = _button.focusedColor = UiKit.Ground;
            _button.hoveredColor = _button.pressedColor = UiKit.Raise;
            UiKit.Ink(_button, UiKit.Light);
            _kit.Inset(_button, 24, 0);
            _kit.Shape(_button, UiKit.Logo, UiKit.Accent, 7, (High - UiKit.IconSize) / 2, UiKit.IconSize, UiKit.IconSize);
            _button.eventMouseDown += delegate { _dragFrom = Input.mousePosition; _dragStart = _button.relativePosition; _held = true; _dragged = false; };
            UiKit.OnClick(_button, delegate { if (!_dragged) _controller.ToggleWindow(); });
            Refresh();
        }

        public bool Outdated { get { return _kit.Outdated; } }

        public void Refresh()
        {
            Settings s = _controller.Settings;
            bool hasKey = s.WindowKey != Settings.NoKey;
            // Without a shortcut the button is the only way in, so it stays.
            _button.isVisible = s.ShowButton || !hasKey;
            _button.tooltip = hasKey ? string.Format(Text.OpenTip, s.WindowKey) : Text.OpenTipNoKey;
            Vector2 screen = UIView.GetAView().GetScreenResolution();
            if (!_held) _kit.Move(_button, s.HasButtonPosition ? new Vector2(s.ButtonX, s.ButtonY) : new Vector2(screen.x - FromRight, FromTop), screen);
        }

        /// <summary>Every frame, because the mouse can leave the button while it is dragged.</summary>
        public void Tick()
        {
            if (!_held) { if (_button.isVisible) UiKit.Settle(_button); return; }
            Vector2 screen = UIView.GetAView().GetScreenResolution();
            Vector3 moved = Input.mousePosition - _dragFrom;
            if (moved.sqrMagnitude > Still * Still) _dragged = true;
            if (_dragged) _kit.Move(_button, new Vector2(_dragStart.x + moved.x * screen.x / Screen.width, _dragStart.y - moved.y * screen.y / Screen.height), screen);
            if (Input.GetMouseButton(0)) return;
            _held = false;
            if (!_dragged) return;
            Settings s = _controller.Settings;
            s.HasButtonPosition = true;
            s.ButtonX = _button.relativePosition.x;
            s.ButtonY = _button.relativePosition.y;
            _controller.SaveSoon();
        }

        public void Destroy()
        {
            if (_button != null) { _button.isVisible = false; UnityEngine.Object.Destroy(_button.gameObject); }
            _kit.Destroy();
        }
    }
}
