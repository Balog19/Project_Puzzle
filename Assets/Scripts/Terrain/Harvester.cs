using System.Collections.Generic;
using Puzzle.Core;
using Puzzle.Economy;
using Puzzle.Grid;
using UnityEngine;

namespace Puzzle.Terrain
{
    /// <summary>
    /// A building that lives off the land around it (a Lumberjack cutting wood from forest tiles).
    /// Reached via <c>building.Harvester</c>; created by BuildingSystem when BuildingData.Harvests and ticked in the
    /// Production phase.
    /// It works in whole loads: every <see cref="IntervalTicks"/> (faster on good land) it takes <see cref="Amount"/>
    /// (e.g. 1 Wood) from one tile in range and puts it in the building's stock. It always picks the tile holding the
    /// <b>most</b> (nearest wins ties), and only tiles holding at least a full load, so it spreads its cutting across
    /// the forest and comes back to a tile once it has regrown. With nothing ready it waits, then cuts as soon as a
    /// tile has regrown enough.
    /// </summary>
    public class Harvester : ITickable
    {
        /// <summary>The tile tag it harvests (e.g. Forest).</summary>
        public TileTag Tag { get; }

        /// <summary>Range in cells around the building's footprint.</summary>
        public float Radius { get; }

        /// <summary>How much it takes from a tile in one go (e.g. 1 Wood).</summary>
        public float Amount { get; }

        /// <summary>Ticks between loads at 100% speed (20 ticks = 1 second).</summary>
        public int IntervalTicks { get; }

        /// <summary>Land speed multiplier (1 = normal).</summary>
        public float Efficiency { get; }

        /// <summary>How far along the current load is, 0-1.</summary>
        public float Progress => IntervalTicks > 0 ? Mathf.Clamp01(_progress / IntervalTicks) : 0f;

        /// <summary>True when a load is ready but no tile in range holds enough (waiting for regrowth).</summary>
        public bool IsWaiting { get; private set; }

        /// <summary>What it harvests (the resource on its tiles, e.g. Wood), once known.</summary>
        public ResourceType Resource { get; private set; }

        /// <summary>Every cell within range (whatever is on it), nearest first.</summary>
        public IReadOnlyList<Vector2Int> CellsInRange => _cells;

        private readonly TileMap _tiles;
        private readonly Inventory _target;
        private readonly List<Vector2Int> _cells;
        private float _progress;

        public Harvester(TileMap tiles, Inventory target, RectInt footprint, TileTag tag, float radius,
            float amount, int intervalTicks, float efficiency)
        {
            _tiles = tiles;
            _target = target;
            Tag = tag;
            Radius = radius;
            Amount = amount;
            IntervalTicks = Mathf.Max(1, intervalTicks);
            Efficiency = efficiency;
            _cells = tiles.Grid.CellsWithin(footprint, radius);

            // Nearest first; ties in a fixed order (row, then column) so the cutting pattern is always the same.
            _cells.Sort((a, b) =>
            {
                int byDistance = GridMap.DistanceToFootprint(a, footprint).CompareTo(GridMap.DistanceToFootprint(b, footprint));
                if (byDistance != 0) return byDistance;
                return a.y != b.y ? a.y.CompareTo(b.y) : a.x.CompareTo(b.x);
            });

            foreach (Vector2Int cell in _cells)
            {
                if (!Matches(cell) || _tiles.GetResourceType(cell) == null) continue;
                Resource = _tiles.GetResourceType(cell);
                break;
            }
        }

        /// <summary>What it's cutting of one resource per tick right now (0 while waiting for regrowth).</summary>
        public float CurrentOutputPerTick(ResourceType type)
        {
            if (type == null || type != Resource || IsWaiting) return 0f;
            return Amount / IntervalTicks * Efficiency * GameModifiers.Production(Resource, false);
        }

        public void Tick()
        {
            if (_progress < IntervalTicks)
            {
                _progress += Efficiency * GameModifiers.Production(Resource, false);
                if (_progress < IntervalTicks) return;
            }

            // A load is ready: cut it from the fullest tile that holds enough, or wait for one to regrow.
            Vector2Int? cell = PickTile();
            IsWaiting = cell == null;
            if (cell == null) return;

            ResourceType resource = _tiles.GetResourceType(cell.Value);
            float taken = _tiles.TakeResource(cell.Value, Amount);
            if (taken > 0f) _target.Add(resource, taken);
            Resource = resource;
            _progress = 0f;
        }

        /// <summary>The tile it would cut from now: holds at least a full load, and the most of all such tiles.</summary>
        public Vector2Int? PickTile()
        {
            Vector2Int? best = null;
            float bestAmount = 0f;
            foreach (Vector2Int cell in _cells)
            {
                if (!Matches(cell)) continue;
                float amount = _tiles.GetResource(cell);
                if (amount + 0.0001f < Amount || amount <= bestAmount) continue;
                best = cell;
                bestAmount = amount;
            }
            return best;
        }

        /// <summary>Tiles in range that have the tag (e.g. forest tiles), whether or not anything is left on them.</summary>
        public int MatchingCells()
        {
            int count = 0;
            foreach (Vector2Int cell in _cells)
            {
                if (Matches(cell)) count++;
            }
            return count;
        }

        /// <summary>Everything held on the matching tiles in range (e.g. all the wood around a Lumberjack).</summary>
        public float TotalInRange()
        {
            float total = 0f;
            foreach (Vector2Int cell in _cells)
            {
                if (Matches(cell)) total += _tiles.GetResource(cell);
            }
            return total;
        }

        private bool Matches(Vector2Int cell) => (_tiles.GetTags(cell) & Tag) != 0;
    }
}
