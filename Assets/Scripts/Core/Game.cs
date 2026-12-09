using Puzzle.Buildings;
using Puzzle.Economy;
using Puzzle.Grid;
using Puzzle.Population;
using Puzzle.Terrain;
using Puzzle.Transport;
using UnityEngine;

namespace Puzzle.Core
{
    /// <summary>
    /// The one object that runs the game (like Unreal's GameMode owning its subsystems).
    /// Place a single "Game" object in the scene and assign a <see cref="GameConfig"/>; it creates every
    /// system as a plain C# object and wires them together. Everything else reaches them through
    /// <see cref="Instance"/>, e.g. <c>Game.Instance.Resources.Get(wood)</c>.
    ///
    /// Systems, in creation order: Grid, Tiles (terrain), TerrainView, Scenery, GridView, Ticks, Resources (storage pool),
    /// Buildings, Roads, Supply, Population. The grid is centered on this object's position.
    /// </summary>
    [DefaultExecutionOrder(-1000)]
    public class Game : MonoBehaviour
    {
        /// <summary>The running game. Set in Awake, before any other script's Awake.</summary>
        public static Game Instance { get; private set; }

        [Tooltip("All design values for this game: grid, tick rate, resources, buildings, population.")]
        [SerializeField] private GameConfig config;

        public GameConfig Config => config;

        // ---------- Systems (created in Awake, in dependency order) ----------

        /// <summary>Cell data and world/cell conversions.</summary>
        public GridMap Grid { get; private set; }
        /// <summary>The land: tile type, tags and resources per cell, and trees (from GameConfig.Terrain).</summary>
        public TileMap Tiles { get; private set; }
        /// <summary>The coloured terrain mesh under the grid lines (null without terrain settings).</summary>
        public TerrainView TerrainView { get; private set; }
        /// <summary>Purely visual land around the map (null if GameConfig.SceneryMargin is 0 or there's no terrain).</summary>
        public SceneryView Scenery { get; private set; }
        /// <summary>The grid overlay in the world, including cursor and selection highlights.</summary>
        public GridView GridView { get; private set; }
        /// <summary>The fixed game clock.</summary>
        public TickSystem Ticks { get; private set; }
        /// <summary>The shared storage pool (all storages + the starting stockpile); pays building costs.</summary>
        public ResourceSystem Resources { get; private set; }
        /// <summary>Placing, finding and removing buildings.</summary>
        public BuildingSystem Buildings { get; private set; }
        /// <summary>Road tiles: auto-connecting pieces and road distances.</summary>
        public RoadSystem Roads { get; private set; }
        /// <summary>Road reach between buildings: what houses can take from, what storages collect from.</summary>
        public SupplySystem Supply { get; private set; }
        public FarmSystem Farms { get; private set; }
        public Puzzle.Population.CitizenView Citizens { get; private set; }
        /// <summary>People, their needs, and housing.</summary>
        public PopulationSystem Population { get; private set; }

        // ---------- Lifecycle ----------

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Debug.LogError("There is more than one Game object in the scene; disabling this one.", this);
                enabled = false;
                return;
            }

            if (config == null)
            {
                Debug.LogError("Game has no GameConfig assigned. Create one via Create > Puzzle > Game Config.", this);
                enabled = false;
                return;
            }

            Instance = this;

            Grid = CreateGrid();
            Tiles = new TileMap(Grid, config.Terrain, CreateChild("Terrain Models"));
            if (config.Terrain != null)
                TerrainView = TerrainView.Create(Tiles, config.TerrainMaterial, 0f, config.TerrainColorVariation,
                    config.FertilityShading, transform);
            if (config.Terrain != null && config.SceneryMargin > 0)
                Scenery = SceneryView.Create(Grid, config.Terrain, config.SceneryMargin, config.TerrainMaterial,
                    config.TerrainColorVariation, config.FertilityShading, transform);
            GridView = GridView.Create(Grid, config.GridMaterial, config.GridOverlayHeight, transform);
            Ticks = new TickSystem(config.TicksPerSecond, config.MaxTicksPerFrame);
            Ticks.Register(Tiles, TickPhase.Production); // nature regrows before buildings harvest
            Resources = new ResourceSystem(config.Resources);
            Buildings = new BuildingSystem(Grid, Tiles, Resources, Ticks, CreateChild("Buildings"));
            Farms = new FarmSystem(Buildings, Tiles);
            Roads = new RoadSystem(Grid, Buildings);
            Supply = new SupplySystem(Roads, Buildings, Resources, Ticks, config.MaxSupplyRoadDistance);
            Population = new PopulationSystem(config, Resources, Buildings, Ticks, Supply);
            if (config.ShowCitizens) Citizens = Puzzle.Population.CitizenView.Create(this, CreateChild("Citizens"));
        }

        private void Update()
        {
            Ticks.Advance(Time.deltaTime);
        }

        private void OnDestroy()
        {
            if (Instance != this) return;

            Population?.Dispose();
            Supply?.Dispose();
            Farms?.Dispose();
            Roads?.Dispose();
            Instance = null;
        }

        // ---------- Helpers ----------

        /// <summary>Bottom-left corner of cell (0,0) for a grid centered on <paramref name="center"/>.</summary>
        public static Vector3 GridOriginFor(Vector3 center, GameConfig c) =>
            center - new Vector3(c.GridWidth * c.CellSize, 0f, c.GridHeight * c.CellSize) * 0.5f;

        /// <summary>
        /// The grid this Game uses, built from its config and position. Works outside Play mode too
        /// (the Level Painter uses it), so editor tools always agree with the running game.
        /// </summary>
        public GridMap CreateGrid() =>
            config == null ? null : new GridMap(config.GridWidth, config.GridHeight, config.CellSize, GridOriginFor(transform.position, config));

        private Transform CreateChild(string childName)
        {
            var child = new GameObject(childName).transform;
            child.SetParent(transform, false);
            return child;
        }

        // ---------- Scene view ----------

        private void OnDrawGizmos()
        {
            if (config == null) return;

            // Grid outline, so the play area is visible while editing.
            Vector3 origin = GridOriginFor(transform.position, config);
            Vector3 size = new Vector3(config.GridWidth * config.CellSize, 0f, config.GridHeight * config.CellSize);
            Gizmos.color = new Color(1f, 1f, 1f, 0.6f);
            Gizmos.DrawWireCube(origin + size * 0.5f, size);
        }
    }
}
