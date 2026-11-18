using System.Collections.Generic;
using Puzzle.Grid;
using UnityEngine;

namespace Puzzle.Terrain
{
    /// <summary>
    /// The harvesting side of a building that lives off the land around it (a Lumberjack cutting trees).
    /// Reached via <c>building.Harvester</c>; created by BuildingSystem when BuildingData.Harvests.
    /// Every tick its Producer calls <see cref="Harvest"/>: it takes up to HarvestPerTick abundance from the
    /// tiles in range with the harvest tag, <b>nearest tile first</b> (it clears the closest patch, then works
    /// outwards), and the producer's output is scaled by how much it found. Tiles regrow on their own (TileMap);
    /// regrowth near the hut is re-cut first, so the worked area stays clear while the building works.
    /// </summary>
    public class Harvester
    {
        /// <summary>The tile tag it harvests (e.g. Forest).</summary>
        public TileTag Tag { get; }

        /// <summary>Range in cells around the building's footprint.</summary>
        public float Radius { get; }

        /// <summary>Abundance it wants per tick, across all tiles in range.</summary>
        public float PerTick { get; }

        /// <summary>Every cell within range (whatever is on it), nearest first.</summary>
        public IReadOnlyList<Vector2Int> CellsInRange => _cells;

        /// <summary>Fraction of <see cref="PerTick"/> found on the last tick (1 = full harvest, 0 = nothing left).</summary>
        public float LastFraction { get; private set; } = 1f;

        private readonly TileMap _tiles;
        private readonly List<Vector2Int> _cells;
        private readonly List<Vector2Int> _active = new List<Vector2Int>();

        public Harvester(TileMap tiles, RectInt footprint, TileTag tag, float radius, float perTick)
        {
            _tiles = tiles;
            Tag = tag;
            Radius = radius;
            PerTick = perTick;
            _cells = tiles.Grid.CellsWithin(footprint, radius);

            // Nearest first; ties in a fixed order (row, then column) so the cutting pattern is always the same.
            _cells.Sort((a, b) =>
            {
                int byDistance = GridMap.DistanceToFootprint(a, footprint).CompareTo(GridMap.DistanceToFootprint(b, footprint));
                if (byDistance != 0) return byDistance;
                return a.y != b.y ? a.y.CompareTo(b.y) : a.x.CompareTo(b.x);
            });
        }

        /// <summary>Tiles in range that have the tag (e.g. forest tiles), whether or not anything is left on them.</summary>
        public int MatchingCells()
        {
            int count = 0;
            foreach (Vector2Int cell in _cells)
            {
                if ((_tiles.GetTags(cell) & Tag) != 0) count++;
            }
            return count;
        }

        /// <summary>Tiles in range with the tag that still have something left.</summary>
        public int ActiveCells()
        {
            CollectActive();
            return _active.Count;
        }

        /// <summary>Takes this tick's harvest from the nearest tiles first and returns the fraction of <see cref="PerTick"/> found.</summary>
        public float Harvest()
        {
            float remaining = PerTick;

            foreach (Vector2Int cell in _cells)
            {
                if (remaining <= 0.0000001f) break;
                if ((_tiles.GetTags(cell) & Tag) == 0) continue;

                remaining -= _tiles.TakeAbundance(cell, remaining);
            }

            LastFraction = PerTick > 0f ? Mathf.Clamp01((PerTick - remaining) / PerTick) : 0f;
            return LastFraction;
        }

        private void CollectActive()
        {
            _active.Clear();
            foreach (Vector2Int cell in _cells)
            {
                if ((_tiles.GetTags(cell) & Tag) != 0 && _tiles.GetAbundance(cell) > 0f) _active.Add(cell);
            }
        }
    }
}
