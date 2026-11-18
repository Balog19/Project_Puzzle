using Puzzle.Buildings;
using Puzzle.Core;
using UnityEngine;

namespace Puzzle.Player
{
    /// <summary>
    /// Demolishing buildings (turned on by the HUD's Demolish button).
    /// - The building under the mouse is highlighted in red.
    /// - Select destroys it, along with any goods it was holding (BuildingSystem.Remove). No refund.
    /// - Stays on so several can be demolished; Cancel (or the button again) goes back to SelectMode.
    /// </summary>
    public class DemolishMode : IInteractionMode
    {
        /// <summary>The building under the mouse, or null.</summary>
        public Building Hovered { get; private set; }

        private readonly PlayerController _player;
        private readonly Game _game;

        public DemolishMode(PlayerController player, Game game)
        {
            _player = player;
            _game = game;
        }

        public void Enter()
        {
            Hovered = null;
            _game.GridView.Clear();
        }

        public void Exit()
        {
            Hovered = null;
            _game.GridView.Clear();
        }

        public void Update(in PointerInfo pointer)
        {
            Hovered = BuildingAt(pointer);
            _game.GridView.SetCursor(Hovered == null ? pointer.Cell : null);
            _game.GridView.SetArea(Hovered != null ? Hovered.Area : (RectInt?)null, valid: false);
        }

        public void OnSelectPressed(in PointerInfo pointer)
        {
            Building building = BuildingAt(pointer);
            if (building == null) return;

            _game.Buildings.Remove(building);
            Hovered = null;
        }

        public void OnSelectReleased(in PointerInfo pointer) { }

        public void OnCancel() => _player.EnterSelectMode();

        private Building BuildingAt(in PointerInfo pointer) =>
            pointer.Cell.HasValue && _game.Buildings.TryGetAt(pointer.Cell.Value, out Building building) ? building : null;
    }
}
