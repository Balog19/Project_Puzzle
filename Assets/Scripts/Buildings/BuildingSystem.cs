using System;
using System.Collections.Generic;
using Puzzle.Core;
using Puzzle.Economy;
using Puzzle.Grid;
using Puzzle.Terrain;
using UnityEngine;

namespace Puzzle.Buildings
{
    /// <summary>
    /// Places, finds and removes buildings. Plain C# object created by Game.
    /// Placing checks the map, free space, land rules (TileMap) and cost; then pays, spawns the prefab (or a placeholder),
    /// marks the grid cells, clears/converts the land, and starts production (times land efficiency) and upkeep;
    /// other systems react through <see cref="Placed"/> / <see cref="Removed"/> (e.g. PopulationSystem adds housing).
    /// </summary>
    public class BuildingSystem
    {
        /// <summary>Raised after a building has been placed and set up.</summary>
        public event Action<Building> Placed;

        /// <summary>Raised just before a building is destroyed.</summary>
        public event Action<Building> Removed;

        /// <summary>Every placed building, in placement order.</summary>
        public IReadOnlyList<Building> All => _buildings;

        private readonly GridMap _grid;
        private readonly ResourceSystem _resources;
        private readonly TickSystem _ticks;
        private readonly Transform _parent;
        private readonly TileMap _tiles;
        private readonly List<Building> _buildings = new List<Building>();
        private readonly Dictionary<Vector2Int, Building> _byCell = new Dictionary<Vector2Int, Building>();

        /// <param name="tiles">The land, for land rules and efficiency (may be null: everything allowed, 100%).</param>
        public BuildingSystem(GridMap grid, TileMap tiles, ResourceSystem resources, TickSystem ticks, Transform parent)
        {
            _grid = grid;
            _tiles = tiles;
            _resources = resources;
            _ticks = ticks;
            _parent = parent;
        }

        // ---------- Queries ----------

        /// <summary>The footprint of a building centered on a cell (may be out of bounds).</summary>
        public static RectInt FootprintAt(BuildingData data, Vector2Int centerCell)
        {
            Vector2Int size = data.Size;
            return new RectInt(centerCell - (size - Vector2Int.one) / 2, size);
        }

        public bool IsAreaFree(RectInt area) => _grid.IsAreaAll(area, CellState.Empty);

        public bool CanAfford(BuildingData data) => data != null && _resources.CanAfford(data.Cost);

        /// <summary>True if the building can go here: inside the map, free, allowed on this land, and affordable.</summary>
        public bool CanPlace(BuildingData data, RectInt area) => CheckPlacement(data, area, out _, out _);

        /// <summary>
        /// Checks a placement in order (outside the map, space taken, land rules, cost) and says why it fails.
        /// <paramref name="efficiency"/> is how good the land is for it (1 = normal), worked out before the cost check
        /// so the player can still see it when they can't afford the building yet.
        /// </summary>
        public bool CheckPlacement(BuildingData data, RectInt area, out string reason, out float efficiency)
        {
            efficiency = 0f;
            if (data == null) { reason = null; return false; }
            if (!_grid.InBounds(area)) { reason = "Outside the map"; return false; }
            if (!IsAreaFree(area)) { reason = "Space is taken"; return false; }
            if (_tiles != null && !_tiles.CanPlace(data, area, out reason)) return false;

            efficiency = LandEfficiency(data, area);
            if (!CanAfford(data)) { reason = "Not enough resources"; return false; }

            reason = null;
            return true;
        }

        /// <summary>How good the land is for this building here (1 = normal, 1.5 = 50% faster production).</summary>
        public float LandEfficiency(BuildingData data, RectInt area) =>
            _tiles != null ? _tiles.GetEfficiency(data, area) : 1f;

        /// <summary>Total upkeep of one resource across all buildings, per tick.</summary>
        public float UpkeepPerTick(ResourceType type)
        {
            float total = 0f;
            foreach (Building building in _buildings)
            {
                if (building.Upkeep == null) continue;
                foreach (ResourceAmount item in building.Upkeep.CostPerTick)
                {
                    if (item.Type == type) total += item.Amount;
                }
            }
            return total;
        }

        /// <summary>Total production of one resource across all buildings, per tick.</summary>
        public float ProductionPerTick(ResourceType type)
        {
            float total = 0f;
            foreach (Building building in _buildings)
            {
                if (building.Producer != null) total += building.Producer.AverageOutputPerTick(type);
            }
            return total;
        }

        /// <summary>
        /// How much of one resource all buildings are making per tick right now: producers (with land speed and
        /// rule changes) plus harvesters that aren't waiting for regrowth.
        /// </summary>
        public float CurrentProductionPerTick(ResourceType type)
        {
            float total = 0f;
            foreach (Building building in _buildings)
            {
                if (building.Producer != null) total += building.Producer.CurrentOutputPerTick(type);
                if (building.Harvester != null) total += building.Harvester.CurrentOutputPerTick(type);
            }
            return total;
        }

        /// <summary>Every building with at least one cell inside the area, each listed once.</summary>
        public List<Building> GetInArea(RectInt area)
        {
            var found = new List<Building>();
            foreach (Vector2Int cell in area.allPositionsWithin)
            {
                if (TryGetAt(cell, out Building building) && !found.Contains(building)) found.Add(building);
            }
            return found;
        }

        /// <summary>The building covering a cell, if any.</summary>
        public bool TryGetAt(Vector2Int cell, out Building building) =>
            _byCell.TryGetValue(cell, out building) && building != null;

        // ---------- Placing & removing ----------

        /// <summary>Pays for and places a building. Returns null if it can't be placed there.</summary>
        /// <param name="model">Which of its models to spawn (e.g. the house style the ghost showed). Null = a random one.</param>
        public Building Place(BuildingData data, RectInt area, Quaternion rotation, GameObject model = null)
        {
            if (data == null)
            {
                Debug.LogWarning("Can't place a building with no data.");
                return null;
            }

            if (!CheckPlacement(data, area, out _, out float efficiency) || !_resources.TrySpend(data.Cost)) return null;

            GameObject instance = Spawn(data, area, rotation, model != null ? model : data.PickPrefab());
            Building building = instance.AddComponent<Building>();
            building.Init(data, area, efficiency);
            if (_tiles != null) _tiles.ApplyBuilding(data, area); // clear trees, forest -> grass...

            _grid.SetArea(area, CellState.Occupied);
            foreach (Vector2Int cell in area.allPositionsWithin)
            {
                _byCell[cell] = building;
            }

            if (data.Produces || data.Harvests) building.Inventory = new Inventory();

            if (data.Produces)
            {
                building.Producer = new Producer(building.Inventory, data.ProductionPerTick, efficiency, data.UsesFertility,
                    data.ProductionIntervalTicks);
                _ticks.Register(building.Producer, TickPhase.Production);
            }

            // Harvesters (e.g. Lumberjack) cut loads from the land around them into their own stock.
            if (data.Harvests && _tiles != null && _tiles.IsReady)
            {
                building.Harvester = new Harvester(_tiles, building.Inventory, area, data.HarvestTag, data.HarvestRadius,
                    data.HarvestAmount, data.HarvestIntervalTicks, efficiency);
                _ticks.Register(building.Harvester, TickPhase.Production);
            }

            if (data.HasUpkeep)
            {
                building.Upkeep = new Upkeep(_resources, data.UpkeepPerTick);
                _ticks.Register(building.Upkeep, TickPhase.Consumption);
            }

            _buildings.Add(building);
            Placed?.Invoke(building);
            return building;
        }

        // The model if there is one. Otherwise an empty object: roads get their piece from RoadSystem,
        // other buildings get a placeholder box until a model is assigned.
        private GameObject Spawn(BuildingData data, RectInt area, Quaternion rotation, GameObject model)
        {
            Vector3 position = _grid.AreaToWorldCenter(area);
            if (model != null) return UnityEngine.Object.Instantiate(model, position, rotation, _parent);

            var instance = new GameObject(data.DisplayName);
            instance.transform.SetParent(_parent, false);
            instance.transform.SetPositionAndRotation(position, Quaternion.identity);
            if (!data.IsRoad) Placeholders.Building(data.Size, _grid.CellSize, instance.transform);
            return instance;
        }

        /// <summary>
        /// Removes (demolishes) a building: stops its features, deletes the goods it was holding, frees its cells,
        /// puts the land's trees back (regrowing from nothing) and destroys it. No refund; the shared storage pool is untouched.
        /// </summary>
        public void Remove(Building building)
        {
            if (building == null || !_buildings.Remove(building)) return;

            Removed?.Invoke(building);

            if (building.Producer != null) _ticks.Unregister(building.Producer);
            if (building.Harvester != null) _ticks.Unregister(building.Harvester);
            if (building.Upkeep != null) _ticks.Unregister(building.Upkeep);
            if (building.Inventory != null) building.Inventory.Clear();

            _grid.SetArea(building.Area, CellState.Empty);
            foreach (Vector2Int cell in building.Area.allPositionsWithin)
            {
                _byCell.Remove(cell);
            }
            if (_tiles != null) _tiles.RestoreLand(building.Area);

            UnityEngine.Object.Destroy(building.gameObject);
        }
    }
}
