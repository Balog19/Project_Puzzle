using System;
using System.Collections.Generic;
using Puzzle.Economy;
using Puzzle.Terrain;
using UnityEngine;

namespace Puzzle.Buildings
{
    /// <summary>
    /// The models a road switches between as it connects to neighbouring roads. One model per piece;
    /// the game rotates it. Each model, at rotation 0, should have its pivot at the tile's centre and base, and:
    /// Straight runs north-south (along +Z), Corner joins north and east, T joins north, east and south.
    /// Leave any empty to use a simple placeholder. Dead ends and lone tiles use Straight.
    /// </summary>
    [Serializable]
    public class RoadPieces
    {
        [Tooltip("Runs north-south (along +Z) at rotation 0. Also used for dead ends and lone tiles.")]
        public GameObject straight;
        [Tooltip("Joins north and east at rotation 0.")]
        public GameObject corner;
        [Tooltip("Joins north, east and south at rotation 0 (open to the west).")]
        public GameObject tJunction;
        [Tooltip("Joins all four sides.")]
        public GameObject cross;
    }

    /// <summary>
    /// One building type: what it looks like, its footprint, what it costs, and what it does.
    /// All rates are per tick (20 ticks = 1 second by default).
    /// Data asset (like an Unreal Data Asset). Create via Create > Puzzle > Building and add it to
    /// the GameConfig's Buildings list to give it a button in its category's build tray.
    /// Land rules and efficiency decide where it may go and how fast it produces there (see TileMap).
    /// </summary>
    [CreateAssetMenu(menuName = "Puzzle/Building", fileName = "NewBuilding")]
    public class BuildingData : ScriptableObject
    {
        [Tooltip("Name shown in the UI.")]
        [SerializeField] private string displayName = "Building";
        [Tooltip("Build-menu group this building is listed under.")]
        [SerializeField] private BuildingCategory category;
        [Tooltip("Icon on its build button. Without one, the button shows the name's first letter.")]
        [SerializeField] private Sprite icon;
        [Tooltip("Model spawned when placed; its pivot should be at the base. Empty = a placeholder box. Roads use Road Pieces instead.")]
        [SerializeField] private GameObject prefab;
        [Tooltip("Optional: several models for this building (e.g. 4 house styles). Each one placed picks one at random; " +
                 "the placement ghost shows the one you're about to get. Empty = always use Prefab.")]
        [SerializeField] private List<GameObject> prefabVariants = new List<GameObject>();
        [Tooltip("Footprint in cells (x = grid X, y = grid Z).")]
        [SerializeField] private Vector2Int size = Vector2Int.one;
        [Tooltip("People who can live here. 0 = not a house.")]
        [SerializeField, Min(0)] private int housingCapacity;

        [Header("Cost")]
        [Tooltip("Paid from the resource pool when placed.")]
        [SerializeField] private List<ResourceAmount> cost = new List<ResourceAmount>();

        [Header("Per tick")]
        [Tooltip("Resources it makes: every tick, or once per cycle if Production Interval Ticks is set (e.g. 1 Wheat). Leave empty for none.")]
        [SerializeField] private List<ResourceAmount> productionPerTick = new List<ResourceAmount>();
        [Tooltip("0 = make the Production amounts every tick. N = make them once every N ticks at 100% land speed " +
                 "(20 ticks = 1 second, so 10 = every half second). Good land and rule changes make the cycle faster or slower.")]
        [SerializeField, Min(0)] private int productionIntervalTicks;
        [Tooltip("Running cost charged every tick (usually Money; Money can go into debt).")]
        [SerializeField] private List<ResourceAmount> upkeepPerTick = new List<ResourceAmount>();

        [Header("Land Rules")]
        [Tooltip("every cell must have ALL of these tags. None = no requirement")]
        [SerializeField] private TileTag requiredTags = TileTag.None;
        [Tooltip("at least one cell must have one of these (ex: Shore for a well). None = no requirement")]
        [SerializeField] private TileTag requireAnyTags = TileTag.None;
        [Tooltip("no cell can have any of these")]
        [SerializeField] private TileTag forbiddenTags = TileTag.Water;
        [Tooltip("allow tiles marked not buildable (a mine on rock, a bridge over water)")]
        [SerializeField] private bool ignoreUnbuildable;
        [Tooltip("remove trees/rocks under the building")]
        [SerializeField] private bool clearDecorations = true;
        [Tooltip("turn the land into its cleared version (forest -> grass)")]
        [SerializeField] private bool convertToClearedTile;

        [Header("Land efficiency")]
        [Tooltip("production speed multipliers for footprint cells with a tag (Forest x1.5 for a lumberjack)")]
        [SerializeField] private List<TileBonus> tileBonuses = new List<TileBonus>();
        [Tooltip("production speed also scales with the land's fertility (farms)")]
        [SerializeField] private bool usesFertility;

        [Header("Harvest")]
        [Tooltip("Cuts the resource held on nearby tiles with this tag (Forest for a lumberjack) into its own stock. None = doesn't harvest.")]
        [SerializeField] private TileTag harvestTag = TileTag.None;
        [Tooltip("Tiles whose centre is within this many cells of the building are harvested.")]
        [SerializeField, Min(0f)] private float harvestRadius = 3f;
        [Tooltip("How much it takes from one tile in one go (e.g. 1 Wood). Only tiles holding at least this much are cut; " +
                 "it always picks the tile in range that holds the most.")]
        [SerializeField, Min(0f)] private float harvestAmount = 1f;
        [Tooltip("Ticks between loads at 100% land speed (20 ticks = 1 second, so 200 = one load every 10 seconds).")]
        [SerializeField, Min(1)] private int harvestIntervalTicks = 200;

        [Header("Farm")]
        [Tooltip("Makes this a Farmhouse: its production speed comes from fields of this building (Farmland) touching it, " +
                 "or touching a field that does. Empty = not a farmhouse.")]
        [SerializeField] private BuildingData fieldBuilding;
        [Tooltip("Most fields one Farmhouse can work (fields past this stay unused or go to another Farmhouse).")]
        [SerializeField, Min(1)] private int maxFields = 6;
        [Tooltip("How many 100%-fertile fields make it run at full speed (the Production above). " +
                 "Speed = total fertility of its fields / this. 5 fields at 100% = full speed, 6 = 120%.")]
        [SerializeField, Min(0.01f)] private float fieldsForFullOutput = 5f;

        [Header("Storage")]
        [Tooltip("This is a storage: it collects goods from producers within road range into the shared storage pool, " +
                 "and delivers from that pool to houses within road range.")]
        [SerializeField] private bool isStorage;
        [Tooltip("Most goods this storage moves into the pool per tick, across everything it reaches.")]
        [SerializeField, Min(0f)] private float storageCollectPerTick = 1f;

        [Header("Road")]
        [Tooltip("This is a road: placed by drag-painting, connects to neighbouring roads, and carries goods.")]
        [SerializeField] private bool isRoad;
        [Tooltip("Models the road switches between as it connects. Empty = placeholder.")]
        [SerializeField] private RoadPieces roadPieces = new RoadPieces();

        public string DisplayName => displayName;
        public BuildingCategory Category => category;
        public Sprite Icon => icon;
        public GameObject Prefab => prefab;
        public IReadOnlyList<GameObject> PrefabVariants => prefabVariants;

        /// <summary>True if this building has more than one model to pick from.</summary>
        public bool HasVariants => prefabVariants.Exists(v => v != null);

        /// <summary>A random model from Prefab Variants, or Prefab if there are none (may be null: placeholder).</summary>
        public GameObject PickPrefab()
        {
            int count = 0;
            foreach (GameObject variant in prefabVariants)
            {
                if (variant != null) count++;
            }
            if (count == 0) return prefab;

            int pick = UnityEngine.Random.Range(0, count);
            foreach (GameObject variant in prefabVariants)
            {
                if (variant == null) continue;
                if (pick-- == 0) return variant;
            }
            return prefab;
        }
        public Vector2Int Size => Vector2Int.Max(size, Vector2Int.one);
        public int HousingCapacity => housingCapacity;
        public IReadOnlyList<ResourceAmount> Cost => cost;
        public IReadOnlyList<ResourceAmount> ProductionPerTick => productionPerTick;
        public int ProductionIntervalTicks => productionIntervalTicks;
        public IReadOnlyList<ResourceAmount> UpkeepPerTick => upkeepPerTick;

        public bool Produces => productionPerTick.Count > 0;
        public bool HasUpkeep => upkeepPerTick.Count > 0;
        public bool IsHousing => housingCapacity > 0;
        public bool IsRoad => isRoad;
        public RoadPieces RoadPieces => roadPieces;
        public bool IsStorage => isStorage;

        public BuildingData FieldBuilding => fieldBuilding;
        public int MaxFields => maxFields;
        public float FieldsForFullOutput => fieldsForFullOutput;
        /// <summary>True if this building's speed comes from attached fields (a Farmhouse).</summary>
        public bool IsFarmhouse => fieldBuilding != null;

        public TileTag RequiredTags => requiredTags;
        public TileTag RequireAnyTags => requireAnyTags;
        public TileTag ForbiddenTags => forbiddenTags;
        public bool IgnoreUnbuildable => ignoreUnbuildable;
        public bool ClearDecorations => clearDecorations;
        public bool ConvertToClearedTile => convertToClearedTile;
        public IReadOnlyList<TileBonus> TileBonuses => tileBonuses;
        public bool UsesFertility => usesFertility;

        public TileTag HarvestTag => harvestTag;
        public float HarvestRadius => harvestRadius;
        public float HarvestAmount => harvestAmount;
        public int HarvestIntervalTicks => harvestIntervalTicks;
        public bool Harvests => harvestTag != TileTag.None && harvestAmount > 0f;
        public float StorageCollectPerTick => storageCollectPerTick;
    }
}
