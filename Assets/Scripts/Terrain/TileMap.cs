using System;
using System.Collections.Generic;
using Puzzle.Buildings;
using Puzzle.Core;
using Puzzle.Economy;
using Puzzle.Grid;
using UnityEngine;

namespace Puzzle.Terrain
{
    // decides what buildings/ actions can be taken on land based on its characterisics
    // each land: one tiletype per gridmap cell and per cell tags and resource deposits
    // this sits next to the gridmap which controls empty/blocked/occupied
    // plain system created by Game (Game.Instance.Tiles) from GameConfig.Terrain; generates straight away
    //
    // tiles can also hold a resource, e.g. 10 Wood on a forest tile (the tile type sets which resource and how much).
    // buildings take it (Harvester), it regrows every tick at the tile type's rate up to the full amount, and the
    // tile's models step down through damaged versions (or shrink) as it empties, gone at 0. Cells under a building don't regrow.
    public class TileMap : ITickable
    {
        //raised after the whole map is regenerate
        public event Action Generated;
        // raised when one cells tile or tags change (cleared forest, meteor crater, etc)
        public event Action<Vector2Int> TileChanged;
        // raised when the resource held on a cell changes (harvested or regrown)
        public event Action<Vector2Int> ResourceChanged;

        private readonly GridMap _grid;
        private readonly TerrainSettings _settings;
        private readonly TileDecorator _decorator;
        private readonly Transform _parent;

        private TileType[] _types;
        private TileTag[] _extraTags;
        private float[] _resources;
        private float[] _fertility;
        private List<TileDecoration>[] _decorations;
        private Transform _decorationRoot;

        // cells below their full resource whose type regrows (only these are visited each tick)
        private readonly HashSet<int> _growing = new HashSet<int>();
        private readonly List<int> _growingSnapshot = new List<int>();

        public GridMap Grid => _grid;
        public bool IsReady => _types != null && _types.Length == _grid.Width * _grid.Height;

        /// <param name="settings">How to make the land. Null = no terrain (every cell plain and buildable).</param>
        /// <param name="parent">Where tree/rock models are spawned.</param>
        public TileMap(GridMap grid, TerrainSettings settings, Transform parent)
        {
            _grid = grid;
            _settings = settings;
            _parent = parent;
            _decorator = settings != null ? new TileDecorator(settings.DecorationSeed) : null;

            if (settings != null) Generate();
        }

        public void Generate()
        {
            if (_settings == null)
            {
                Debug.LogError("TileMap: GameConfig has no Terrain Settings");
                return;
            }

            ResetDecorationRoot();

            int count = _grid.Width * _grid.Height;
            _types = new TileType[count];
            _extraTags = new TileTag[count];
            _resources = new float[count];
            _fertility = new float[count];
            _decorations = new List<TileDecoration>[count];
            _growing.Clear();

            _settings.Generate(_grid.Width, _grid.Height, _types, _extraTags);
            _settings.GenerateFertility(_grid.Width, _grid.Height, _fertility);

            for (int i = 0; i < count; i++)
            {
                _resources[i] = _types[i] != null ? _types[i].ResourceAmount : 0f;
            }

            for (int y = 0; y < _grid.Height; y++)
            for (int x = 0; x < _grid.Width; x++)
            {
                var cell = new Vector2Int(x, y);
                int i = Index(cell);
                _decorator.Decorate(this, cell, DecorationsAt(i), _decorationRoot);
                ApplyModels(i);
                UpdateGrowing(i);
            }

            Generated?.Invoke();
        }

        public TileType GetTile(Vector2Int cell) =>
            IsReady && _grid.InBounds(cell) ? _types[Index(cell)] : null;

        public TileTag GetTags(Vector2Int cell)
        {
            if (!IsReady || !_grid.InBounds(cell)) return TileTag.None;
            int i = Index(cell);
            return (_types[i] != null ? _types[i].Tags : TileTag.None) | _extraTags[i];
        }

        /// <summary>How fertile the ground itself is here, 0-1 (big smooth patches across the map), whatever the tile is.</summary>
        public float GetLandFertility(Vector2Int cell) =>
            IsReady && _grid.InBounds(cell) && _fertility != null ? _fertility[Index(cell)] : 1f;

        /// <summary>
        /// Fertility for farming here, 0-1+: the land's fertility times the tile type's multiplier
        /// (1 for grass and forest, 0 for a scorched crater).
        /// </summary>
        public float GetFertility(Vector2Int cell)
        {
            TileType tile = GetTile(cell);
            return tile != null ? GetLandFertility(cell) * tile.Fertility : 0f;
        }

        public void SetTile(Vector2Int cell, TileType type)
        {
            if (!IsReady || !_grid.InBounds(cell) || type == null) return;

            int i = Index(cell);
            _types[i] = type;
            _resources[i] = type.ResourceAmount;

            ClearDecorations(cell);
            _decorator.Decorate(this, cell, DecorationsAt(i), _decorationRoot);
            ApplyModels(i);
            UpdateGrowing(i);

            TileChanged?.Invoke(cell);
            ResourceChanged?.Invoke(cell);
        }

        public void AddTags(Vector2Int cell, TileTag tags)
        {
            if (!IsReady || !_grid.InBounds(cell)) return;
            _extraTags[Index(cell)] |= tags;
            TileChanged?.Invoke(cell);
        }

        public void ClearDecorations(Vector2Int cell)
        {
            if (!IsReady || !_grid.InBounds(cell)) return;
            List<TileDecoration> list = _decorations[Index(cell)];
            if (list == null) return;
            foreach (TileDecoration decoration in list)
                if (decoration.Model != null) UnityEngine.Object.Destroy(decoration.Model);
            list.Clear();
        }

        // ---------- Resources (e.g. wood on a forest tile) ----------

        /// <summary>Which resource this tile holds (e.g. Wood), or null.</summary>
        public ResourceType GetResourceType(Vector2Int cell) => GetTile(cell)?.Resource;

        /// <summary>How much of its resource the tile holds right now (e.g. 7 of 10 Wood).</summary>
        public float GetResource(Vector2Int cell) =>
            IsReady && _grid.InBounds(cell) ? _resources[Index(cell)] : 0f;

        /// <summary>The most this tile can hold (what a fresh tile starts with). 0 = no resource.</summary>
        public float GetResourceMax(Vector2Int cell)
        {
            TileType type = GetTile(cell);
            return type != null && type.HasResource ? type.ResourceAmount : 0f;
        }

        /// <summary>Sets how much a tile holds (clamped to 0..full), updates its models and starts regrowth if needed.</summary>
        public void SetResource(Vector2Int cell, float value)
        {
            if (!IsReady || !_grid.InBounds(cell)) return;

            int i = Index(cell);
            TileType type = _types[i];
            if (type == null || !type.HasResource) return;

            value = Mathf.Clamp(value, 0f, type.ResourceAmount);
            if (Mathf.Approximately(value, _resources[i])) return;

            _resources[i] = value;
            ApplyModels(i);
            UpdateGrowing(i);
            ResourceChanged?.Invoke(cell);
        }

        /// <summary>Takes up to <paramref name="amount"/> from a tile and returns how much was taken.</summary>
        public float TakeResource(Vector2Int cell, float amount)
        {
            if (amount <= 0f) return 0f;
            float current = GetResource(cell);
            float taken = Mathf.Min(amount, current);
            if (taken > 0f) SetResource(cell, current - taken);
            return taken;
        }

        /// <summary>Regrowth: every tile below full grows by its type's rate, except under buildings.</summary>
        public void Tick()
        {
            if (!IsReady || _growing.Count == 0) return;

            _growingSnapshot.Clear();
            _growingSnapshot.AddRange(_growing);

            foreach (int i in _growingSnapshot)
            {
                var cell = new Vector2Int(i % _grid.Width, i / _grid.Width);
                if (_grid.GetState(cell) == CellState.Occupied) continue;

                SetResource(cell, _resources[i] + _types[i].RegrowthPerTick);
            }
        }

        private void UpdateGrowing(int i)
        {
            TileType type = _types[i];
            if (type != null && type.RegrowthPerTick > 0f && _resources[i] < type.ResourceAmount) _growing.Add(i);
            else _growing.Remove(i);
        }

        // models step down through their damage stages (or shrink) as the tile empties; see TileDecorator.ApplyFullness
        private void ApplyModels(int i)
        {
            TileType type = _types[i];
            if (type == null || !type.HasResource) return;
            var cell = new Vector2Int(i % _grid.Width, i / _grid.Width);
            _decorator?.ApplyFullness(type, cell, _decorations[i], _resources[i] / type.ResourceAmount);
        }

        // ---------- Placement rules ----------

        //land rules only
        // GridMap occupancy and cost checked by BuildingSystem
        public bool CanPlace(BuildingData building, RectInt area, out string reason)
        {
            reason = null;
            if (!IsReady) return true;

            bool touchesRequired = building.RequireAnyTags == TileTag.None;

            foreach (Vector2Int cell in area.allPositionsWithin)
            {
                if (!_grid.InBounds(cell)) { reason = "Outside the map"; return false; }

                TileType tile = GetTile(cell);
                TileTag tags = GetTags(cell);
                string name = tile != null ? tile.DisplayName : "this tile";

                if (tile != null && !tile.Buildable && !building.IgnoreUnbuildable)
                { reason = $"Can't build on {name}"; return false; }

                if ((tags & building.ForbiddenTags) != 0)
                { reason = $"Can't build on {name}"; return false; }

                if ((tags & building.RequiredTags) != building.RequiredTags)
                { reason = $"Needs {Pretty(building.RequiredTags)} land"; return false; }

                if ((tags & building.RequireAnyTags) != 0) touchesRequired = true;
            }

            if (!touchesRequired)
            {
                reason = $"Must be on {Pretty(building.RequireAnyTags)}";
                return false;
            }
            return true;
        }

        // average land multiplier across the footprint (1 = normal)
        public float GetEfficiency(BuildingData building, RectInt area)
        {
            if (!IsReady) return 1f;

            float total = 0f;
            int count = 0;
            foreach (Vector2Int cell in area.allPositionsWithin)
            {
                TileType tile = GetTile(cell);
                if (tile == null) continue;

                TileTag tags = GetTags(cell);
                float e = 1f;
                foreach (TileBonus bonus in building.TileBonuses)
                {
                    if (bonus != null && bonus.tag != TileTag.None && (tags & bonus.tag) == bonus.tag)
                        e *= bonus.multiplier;
                }
                if (building.UsesFertility) e *= GetFertility(cell);

                total += e;
                count++;
            }
            return count > 0 ? total / count : 1f;
        }

        // clears trees / converts land under a newly placed building; nothing grows under it
        public void ApplyBuilding(BuildingData building, RectInt area)
        {
            if (!IsReady) return;

            foreach (Vector2Int cell in area.allPositionsWithin)
            {
                TileType tile = GetTile(cell);
                if (building.ConvertToClearedTile && tile != null && tile.ClearedVersion != null)
                    SetTile(cell, tile.ClearedVersion);
                if (building.ClearDecorations)
                    ClearDecorations(cell);
                SetResource(cell, 0f);
            }
        }

        // after a building is demolished: re-spawn the tile models it cleared, starting empty (0 resource)
        // so they regrow visibly (regrowth resumes now that the cells are empty again)
        public void RestoreLand(RectInt area)
        {
            if (!IsReady) return;

            foreach (Vector2Int cell in area.allPositionsWithin)
            {
                if (!_grid.InBounds(cell)) continue;
                int i = Index(cell);
                if (DecorationsAt(i).Count == 0)
                    _decorator.Decorate(this, cell, DecorationsAt(i), _decorationRoot);
                ApplyModels(i);
                UpdateGrowing(i);
            }
        }

        private int Index(Vector2Int cell) => cell.y * _grid.Width + cell.x;

        private List<TileDecoration> DecorationsAt(int index) =>
            _decorations[index] ?? (_decorations[index] = new List<TileDecoration>());

        private void ResetDecorationRoot()
        {
            if (_decorationRoot != null) UnityEngine.Object.Destroy(_decorationRoot.gameObject);
            _decorationRoot = new GameObject("Tile Models").transform;
            _decorationRoot.SetParent(_parent, false);
        }

        private static string Pretty(TileTag tags) => tags.ToString().Replace(", ", " / ");
    }
}
