using Puzzle.Buildings;
using Puzzle.Core;
using UnityEngine;

namespace Puzzle.Player
{
    /// <summary>
    /// Placing a building.
    /// - A ghost of the building and its footprint follow the mouse, snapped to the grid.
    /// - The footprint turns red where it can't be placed (off-grid, occupied, wrong land, or unaffordable);
    ///   <see cref="InvalidReason"/> says which, and <see cref="PreviewEfficiency"/> how good the land is.
    /// - Buildings that harvest the land (Lumberjack) also show their work-area circle.
    /// - Every building is placed at a random quarter-turn (0/90/180/270; non-square footprints only 0/180), and
    ///   buildings with several models (house styles) pick one at random. The ghost shows exactly what you'll get,
    ///   and a new pick is made after each placement.
    /// - Select places it and stays in this mode so more can be placed; Cancel goes back to SelectMode.
    /// </summary>
    public class PlaceBuildingMode : IPlacementMode
    {
        /// <summary>The building being placed.</summary>
        public BuildingData Building { get; private set; }

        public string InvalidReason { get; private set; }
        public float PreviewEfficiency { get; private set; }

        private readonly PlayerController _player;
        private readonly Game _game;
        private GameObject _ghost;
        private GameObject _model;     // the model the next placement will use (shown by the ghost)
        private Quaternion _rotation;  // the rotation the next placement will use (shown by the ghost)

        public PlaceBuildingMode(PlayerController player, Game game)
        {
            _player = player;
            _game = game;
        }

        /// <summary>Sets which building to place. Call before the mode is entered.</summary>
        public void SetBuilding(BuildingData building) => Building = building;

        public void Enter()
        {
            PickNext();
            _game.GridView.SetCursor(null);
        }

        public void Exit()
        {
            if (_ghost != null) Object.Destroy(_ghost);
            _ghost = null;
            _game.GridView.Clear();
        }

        public void Update(in PointerInfo pointer)
        {
            if (!TryGetFootprint(pointer, out RectInt area))
            {
                _ghost.SetActive(false);
                _game.GridView.SetArea(null);
                _game.GridView.SetRange(null);
                _game.GridView.SetGridFocus(null);
                InvalidReason = null;
                PreviewEfficiency = 0f;
                return;
            }

            bool valid = _game.Buildings.CheckPlacement(Building, area, out string reason, out float efficiency);
            InvalidReason = reason;
            PreviewEfficiency = efficiency;

            _ghost.SetActive(true);
            _ghost.transform.position = _game.Grid.AreaToWorldCenter(area);
            _game.GridView.SetArea(area, valid);
            _game.GridView.SetGridFocus(area.center); // grid lines only around what's being placed
            _game.GridView.SetRange(Building.Harvests ? area : (RectInt?)null, Building.HarvestRadius); // work area
        }

        public void OnSelectPressed(in PointerInfo pointer)
        {
            if (TryGetFootprint(pointer, out RectInt area))
            {
                Building placed = _game.Buildings.Place(Building, area, _rotation, _model);
                if (placed != null) PickNext(); // the next one gets a new random rotation (and style)
            }
        }

        public void OnSelectReleased(in PointerInfo pointer) { }

        public void OnCancel() => _player.EnterSelectMode();

        // ---------- Helpers ----------

        // Picks the rotation and model for the next placement and rebuilds the ghost to match (keeping its spot).
        private void PickNext()
        {
            Vector2Int size = Building.Size;
            int turns = size.x == size.y ? Random.Range(0, 4) : Random.Range(0, 2) * 2; // non-square: 0 or 180 only
            Quaternion turn = Quaternion.Euler(0f, turns * 90f, 0f);

            Vector3 position = _ghost != null ? _ghost.transform.position : Vector3.zero;
            bool visible = _ghost != null && _ghost.activeSelf;
            if (_ghost != null) Object.Destroy(_ghost);

            _model = Building.PickPrefab();
            _ghost = SpawnGhost(Building, _model, _game.Grid.CellSize);
            // turn around the world up axis on top of the model's own import rotation (Blender models are often -90 on X)
            _rotation = turn * _ghost.transform.rotation;
            _ghost.transform.SetPositionAndRotation(position, _rotation);
            _ghost.SetActive(visible);
        }

        private bool TryGetFootprint(in PointerInfo pointer, out RectInt area)
        {
            area = pointer.Cell.HasValue ? BuildingSystem.FootprintAt(Building, pointer.Cell.Value) : default;
            return pointer.Cell.HasValue;
        }

        /// <summary>A preview copy of the building (or its placeholder box) that can't block raycasts or physics.</summary>
        private static GameObject SpawnGhost(BuildingData building, GameObject model, float cellSize)
        {
            GameObject ghost;
            if (model != null)
            {
                ghost = Object.Instantiate(model);
            }
            else
            {
                ghost = new GameObject();
                Placeholders.Building(building.Size, cellSize, ghost.transform);
            }
            ghost.name = building.DisplayName + " (Ghost)";

            foreach (Collider col in ghost.GetComponentsInChildren<Collider>())
            {
                col.enabled = false;
            }

            ghost.SetActive(false);
            return ghost;
        }
    }
}
