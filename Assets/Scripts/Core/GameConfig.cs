using System.Collections.Generic;
using Puzzle.Buildings;
using Puzzle.Economy;
using Puzzle.Population;
using Puzzle.Terrain;
using UnityEngine;

namespace Puzzle.Core
{
    /// <summary>
    /// Every design value for a game session in one asset (like Unreal's game/project settings).
    /// Assigned to the <see cref="Game"/> object. Create via Create > Puzzle > Game Config.
    /// Adding a resource or building here is all it takes for it to appear in the HUD.
    /// Every rate in the game is per tick (20 ticks = 1 second at the default tick rate), never per second.
    /// </summary>
    [CreateAssetMenu(menuName = "Puzzle/Game Config", fileName = "GameConfig")]
    public class GameConfig : ScriptableObject
    {
        [Header("Grid")]
        [Tooltip("Number of cells along world X.")]
        [SerializeField, Min(1)] private int gridWidth = 60;
        [Tooltip("Number of cells along world Z.")]
        [SerializeField, Min(1)] private int gridHeight = 60;
        [Tooltip("Size of one cell in world units (meters).")]
        [SerializeField, Min(0.01f)] private float cellSize = 1f;
        [Tooltip("Material using the Puzzle/GridOverlay shader.")]
        [SerializeField] private Material gridMaterial;
        [Tooltip("How far the grid overlay floats above the grid origin, to avoid z-fighting with the ground.")]
        [SerializeField, Min(0f)] private float gridOverlayHeight = 0.02f;

        [Header("Terrain")]
        [Tooltip("How the land is made (tile rules, seed, painted level, trees). Empty = plain, all buildable.")]
        [SerializeField] private TerrainSettings terrain;
        [Tooltip("Material for the terrain mesh (white base colour; the tile colours come from a texture).")]
        [SerializeField] private Material terrainMaterial;
        [Tooltip("Random brightness change per cell so the land looks less flat.")]
        [SerializeField, Range(0f, 0.2f)] private float terrainColorVariation = 0.05f;
        [Tooltip("How much darker buildable land (grass, forest) is at 0% fertility than at 100%. 0 = no difference.")]
        [SerializeField, Range(0f, 1f)] private float fertilityShading = 0.35f;
        [Tooltip("Purely visual land this many tiles wide all around the map, so the void past the edge is never seen. " +
                 "The camera's zoom-out is capped to stay inside it. 0 = none.")]
        [SerializeField, Min(0)] private int sceneryMargin = 60;

        [Header("Time")]
        [Tooltip("Game ticks per second. Production, needs and growth all run on this clock.")]
        [SerializeField, Min(1)] private int ticksPerSecond = 20;
        [Tooltip("Most ticks run in one frame after a hitch.")]
        [SerializeField, Min(1)] private int maxTicksPerFrame = 10;

        [Header("Resources")]
        [Tooltip("Resources shown in the top bar, in this order, with the amount the starting stockpile holds. Building costs are paid from the stockpile.")]
        [SerializeField] private List<ResourceAmount> resources = new List<ResourceAmount>();

        [Header("Buildings")]
        [Tooltip("Build-bar categories, in this order.")]
        [SerializeField] private List<BuildingCategory> categories = new List<BuildingCategory>();
        [Tooltip("Buildable buildings. Each appears in its category's tray, in this order.")]
        [SerializeField] private List<BuildingData> buildings = new List<BuildingData>();

        [Header("Population")]
        [Tooltip("People at the start of the game. They start homeless.")]
        [SerializeField, Min(0)] private int startingPopulation = 5;
        [Tooltip("Ticks between population increases.")]
        [SerializeField, Min(1)] private int growthIntervalTicks = 200;
        [Tooltip("People added each growth interval.")]
        [SerializeField, Min(0)] private int growthAmount = 1;
        [Tooltip("Needs every person has, e.g. Hunger. Each pays its own tax while met.")]
        [SerializeField] private List<NeedType> needs = new List<NeedType>();

        [Header("Transport")]
        [Tooltip("A house can take goods from a building at most this many road tiles away (roads touching either building).")]
        [SerializeField, Min(1)] private int maxSupplyRoadDistance = 10;

        [Header("Taxes")]
        [Tooltip("The resource people pay taxes in.")]
        [SerializeField] private ResourceType money;
        [Tooltip("Money each housed person generates per tick (unless an unmet need blocks their income).")]
        [SerializeField, Min(0f)] private float incomePerTickHoused = 0.02f;

        [Header("Citizens (cosmetic)")]
        [Tooltip("Show one little walking person per citizen, coloured by how they're doing.")]
        [SerializeField] private bool showCitizens = true;
        [Tooltip("Material for the walkers (its colour is replaced). Empty = a plain URP Lit material.")]
        [SerializeField] private Material citizenMaterial;
        [Tooltip("Walker width and height, in world units (a cell is Cell Size wide).")]
        [SerializeField] private Vector2 citizenSize = new Vector2(0.12f, 0.2f);
        [Tooltip("Walking speed in cells per second (each person varies a little).")]
        [SerializeField, Min(0.01f)] private float citizenSpeed = 0.35f;
        [Tooltip("How far from home (in cells) housed people wander.")]
        [SerializeField, Min(1)] private int citizenWanderRadius = 3;
        [Tooltip("Death countdown below this many seconds turns a walker red (above it, orange).")]
        [SerializeField, Min(0f)] private float citizenDyingWarningSeconds = 10f;
        [Tooltip("Housed and every need met.")]
        [SerializeField] private Color citizenHappyColor = new Color32(0x4C, 0xC9, 0x6A, 0xFF);
        [Tooltip("Housed, a need unmet, but not in danger of dying yet.")]
        [SerializeField] private Color citizenUnhappyColor = new Color32(0xF2, 0xD4, 0x4A, 0xFF);
        [Tooltip("Death countdown running.")]
        [SerializeField] private Color citizenStarvingColor = new Color32(0xF2, 0x91, 0x3A, 0xFF);
        [Tooltip("Homeless, or about to die.")]
        [SerializeField] private Color citizenDyingColor = new Color32(0xE5, 0x48, 0x4D, 0xFF);

        public int GridWidth => gridWidth;
        public int GridHeight => gridHeight;
        public float CellSize => cellSize;
        public Material GridMaterial => gridMaterial;
        public float GridOverlayHeight => gridOverlayHeight;

        public TerrainSettings Terrain => terrain;
        public Material TerrainMaterial => terrainMaterial;
        public float TerrainColorVariation => terrainColorVariation;
        public float FertilityShading => fertilityShading;
        public int SceneryMargin => sceneryMargin;

        public int TicksPerSecond => ticksPerSecond;
        public int MaxTicksPerFrame => maxTicksPerFrame;

        /// <summary>Resources in display order; Amount is the starting stock.</summary>
        public IReadOnlyList<ResourceAmount> Resources => resources;
        public IReadOnlyList<BuildingCategory> Categories => categories;
        public IReadOnlyList<BuildingData> Buildings => buildings;

        /// <summary>The buildings listed under a category, in Buildings order.</summary>
        public List<BuildingData> BuildingsIn(BuildingCategory category) =>
            buildings.FindAll(b => b != null && b.Category == category);

        public int StartingPopulation => startingPopulation;
        public int GrowthIntervalTicks => growthIntervalTicks;
        public int GrowthAmount => growthAmount;
        public IReadOnlyList<NeedType> Needs => needs;

        public int MaxSupplyRoadDistance => maxSupplyRoadDistance;

        public ResourceType Money => money;
        public float IncomePerTickHoused => incomePerTickHoused;

        public bool ShowCitizens => showCitizens;
        public Material CitizenMaterial => citizenMaterial;
        public Vector2 CitizenSize => citizenSize;
        public float CitizenSpeed => citizenSpeed;
        public int CitizenWanderRadius => citizenWanderRadius;
        public float CitizenDyingWarningSeconds => citizenDyingWarningSeconds;
        /// <summary>Walker colours from best to worst: happy, unhappy, starving, dying/homeless.</summary>
        public Color[] CitizenColors => new[] { citizenHappyColor, citizenUnhappyColor, citizenStarvingColor, citizenDyingColor };
    }
}
