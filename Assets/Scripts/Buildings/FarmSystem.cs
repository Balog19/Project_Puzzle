using System;
using System.Collections.Generic;
using Puzzle.Economy;
using Puzzle.Terrain;
using UnityEngine;

namespace Puzzle.Buildings
{
    /// <summary>
    /// One Farmhouse and the fields (Farmland) it works. Reached via <c>building.Farm</c>; owned by FarmSystem.
    /// </summary>
    public class Farm
    {
        /// <summary>The Farmhouse building.</summary>
        public Building House { get; }

        /// <summary>The fields it works, nearest first (at most BuildingData.MaxFields).</summary>
        public IReadOnlyList<Building> Fields => _fields;

        internal readonly List<Building> _fields = new List<Building>();
        private readonly TileMap _tiles;

        internal Farm(Building house, TileMap tiles)
        {
            House = house;
            _tiles = tiles;
        }

        /// <summary>Average fertility of its fields (0-1), as farming sees it right now. 0 with no fields.</summary>
        public float AverageFertility => _fields.Count > 0 ? TotalFertility() / _fields.Count : 0f;

        /// <summary>
        /// Production speed: total field fertility / Fields For Full Output (5 fields at 100% = 1).
        /// The fertility-influence rule change (e.g. the potato vote) pulls each field toward 100%.
        /// </summary>
        public float Speed() => TotalFertility() / House.Data.FieldsForFullOutput;

        private float TotalFertility()
        {
            float influence = GameModifiers.FertilityInfluence();
            float total = 0f;
            foreach (Building field in _fields)
            {
                total += Mathf.LerpUnclamped(1f, FieldFertility(field), influence);
            }
            return total;
        }

        // average over the field's footprint (fields are usually 1x1)
        private float FieldFertility(Building field)
        {
            if (_tiles == null || !_tiles.IsReady) return 1f;
            float sum = 0f;
            int count = 0;
            foreach (Vector2Int cell in field.Area.allPositionsWithin)
            {
                sum += _tiles.GetFertility(cell);
                count++;
            }
            return count > 0 ? sum / count : 0f;
        }
    }

    /// <summary>
    /// Links Farmhouses to their fields. A field belongs to a Farmhouse if it touches it, or touches a field that does
    /// (one connected patch, sides only, no diagonals). Each Farmhouse, in placement order, claims the nearest connected
    /// fields that no other Farmhouse has claimed, up to its Max Fields; the search can pass through anyone's fields,
    /// so two Farmhouses on one big patch share it out. A Farmhouse's Producer runs at <see cref="Farm.Speed"/>.
    /// Everything is worked out again whenever a Farmhouse or field is placed or removed.
    /// Plain C# object created by Game after BuildingSystem.
    /// </summary>
    public class FarmSystem : IDisposable
    {
        /// <summary>Raised after fields were reassigned (something farm-related was placed or removed).</summary>
        public event Action Changed;

        public IReadOnlyList<Farm> Farms => _farms;

        private readonly BuildingSystem _buildings;
        private readonly TileMap _tiles;
        private readonly List<Farm> _farms = new List<Farm>();
        private readonly HashSet<Building> _claimed = new HashSet<Building>();
        private readonly HashSet<Building> _visited = new HashSet<Building>();
        private readonly Queue<Building> _queue = new Queue<Building>();

        public FarmSystem(BuildingSystem buildings, TileMap tiles)
        {
            _buildings = buildings;
            _tiles = tiles;
            _buildings.Placed += OnPlaced;
            _buildings.Removed += OnRemoved;
        }

        public void Dispose()
        {
            _buildings.Placed -= OnPlaced;
            _buildings.Removed -= OnRemoved;
        }

        /// <summary>True if a field placed here would touch a Farmhouse that uses it, or another such field.</summary>
        public bool WouldConnect(BuildingData field, RectInt area)
        {
            foreach (Vector2Int cell in Border(area))
            {
                if (!_buildings.TryGetAt(cell, out Building next)) continue;
                if (next.Data == field) return true;
                if (next.Data.FieldBuilding == field) return true;
            }
            return false;
        }

        private void OnPlaced(Building building)
        {
            if (building.Data.IsFarmhouse)
            {
                var farm = new Farm(building, _tiles);
                building.Farm = farm;
                _farms.Add(farm);
                building.Producer?.SetEfficiencySource(farm.Speed);
            }
            if (building.Data.IsFarmhouse || IsFieldType(building.Data)) Recompute(null);
        }

        // Removed is raised just before the building is destroyed: leave it out of the new assignment
        private void OnRemoved(Building building)
        {
            if (building.Farm != null)
            {
                _farms.Remove(building.Farm);
                building.Farm = null;
            }
            if (building.Data.IsFarmhouse || IsFieldType(building.Data)) Recompute(building);
        }

        private bool IsFieldType(BuildingData data)
        {
            foreach (Farm farm in _farms)
            {
                if (farm.House.Data.FieldBuilding == data) return true;
            }
            return false;
        }

        private void Recompute(Building leaving)
        {
            // un-link every field that was worked
            foreach (Building building in _buildings.All)
            {
                if (building.WorkedBy != null) building.WorkedBy = null;
            }
            if (leaving != null) leaving.WorkedBy = null;

            _claimed.Clear();
            foreach (Farm farm in _farms)
            {
                farm._fields.Clear();
                ClaimFields(farm, leaving);
            }
            Changed?.Invoke();
        }

        // breadth-first from the Farmhouse over connected fields of its type, nearest first
        private void ClaimFields(Farm farm, Building leaving)
        {
            BuildingData fieldType = farm.House.Data.FieldBuilding;
            int max = farm.House.Data.MaxFields;
            _visited.Clear();
            _queue.Clear();

            EnqueueNeighbours(farm.House.Area, fieldType, leaving);
            while (_queue.Count > 0 && farm._fields.Count < max)
            {
                Building field = _queue.Dequeue();
                if (!_claimed.Contains(field))
                {
                    _claimed.Add(field);
                    farm._fields.Add(field);
                    field.WorkedBy = farm.House;
                }
                EnqueueNeighbours(field.Area, fieldType, leaving);
            }
        }

        private void EnqueueNeighbours(RectInt area, BuildingData fieldType, Building leaving)
        {
            foreach (Vector2Int cell in Border(area))
            {
                if (!_buildings.TryGetAt(cell, out Building next)) continue;
                if (next == leaving || next.Data != fieldType || !_visited.Add(next)) continue;
                _queue.Enqueue(next);
            }
        }

        // the cells sharing a side with the area (no corners)
        private static IEnumerable<Vector2Int> Border(RectInt area)
        {
            for (int x = area.xMin; x < area.xMax; x++)
            {
                yield return new Vector2Int(x, area.yMin - 1);
                yield return new Vector2Int(x, area.yMax);
            }
            for (int y = area.yMin; y < area.yMax; y++)
            {
                yield return new Vector2Int(area.xMin - 1, y);
                yield return new Vector2Int(area.xMax, y);
            }
        }
    }
}
