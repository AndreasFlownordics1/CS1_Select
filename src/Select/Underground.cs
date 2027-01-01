using ColossalFramework;
using UnityEngine;

namespace CS1Select
{
    /// <summary>
    /// The game's own view of what lies below the land, with tunnels and metro tracks. The button keeps it, and a key shows it for as long as it is
    /// held. While the button is on, the key shows the land. Afterwards the player gets back the view from before.
    /// </summary>
    public class Underground
    {
        private const InfoManager.InfoMode Mode = InfoManager.InfoMode.Underground;

        /// <summary>The player sees it now, whoever has turned it on.</summary>
        public static bool Shown { get { return Singleton<InfoManager>.exists && InfoManager.instance.CurrentMode == Mode; } }

        /// <summary>What the player has clicked.</summary>
        public bool Kept { get; set; }

        private bool _held, _ours;
        private InfoManager.InfoMode _was;
        private InfoManager.SubInfoMode _wasSub;

        /// <summary>In every frame.</summary>
        /// <param name="moving">The player selects and moves. Nothing else needs it.</param>
        /// <param name="key">Such as U.</param>
        /// <returns>True when the button has to be drawn again.</returns>
        public bool Tick(bool moving, string key)
        {
            InfoManager views = InfoManager.instance;
            bool kept = Kept;
            // The player has opened another view, or another tool has closed this one. Then that is what counts.
            if (_ours && views.NextMode != Mode) _ours = _held = Kept = false;
            if (!moving) _held = Kept = false;
            else if (!Shortcuts.Holds(key)) _held = false;
            else if (!Shortcuts.Typing && Shortcuts.Pressed(key)) _held = true;
            bool wants = Kept ^ _held;
            if (wants && !_ours)
            {
                _was = views.NextMode;
                _wasSub = views.NextSubMode;
                if (_was == Mode) { _was = InfoManager.InfoMode.None; _wasSub = InfoManager.SubInfoMode.Default; }
                views.SetCurrentMode(Mode, InfoManager.SubInfoMode.UndergroundTunnels);
            }
            else if (!wants && _ours) views.SetCurrentMode(_was, _wasSub);
            _ours = wants;
            return kept != Kept;
        }
    }
}
