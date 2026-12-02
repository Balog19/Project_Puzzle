using System;
using Puzzle.Economy;
using UnityEngine;

namespace Puzzle.Terrain
{
    // flags so a tile can be multiple things at once
    [Flags]
    public enum TileTag
    {
        None           = 0,
        Ground         = 1 << 0,
        Fertile        = 1 << 1,
        Forest         = 1 << 2,
        Water          = 1 << 3,
        Ore            = 1 << 4,
        Rock           = 1 << 5,
        Shore          = 1 << 6,   //added automatically to land next to water
        ProductionSlot = 1 << 7,
        HousingSlot    = 1 << 8,
    }

    [Serializable]
    public class DecorationSettings
    {
        [Tooltip("models to pick from at random")]
        public GameObject[] prefabs;
        [Tooltip("damaged versions, most intact first (e.g. 75%, 50%, 25%). As the tile is used up each model steps down this list, " +
                 "then disappears; the models on a tile don't all change at once. Empty = shrink the models instead")]
        public GameObject[] damageStages;
        [Tooltip("how many models every tile of this type gets")]
        [Min(0)] public int count = 3;
        [Tooltip("how far each model sits from the tile centre (fraction of cell size); they're spaced evenly around it")]
        [Range(0f, 0.5f)] public float spread = 0.28f;
        [Tooltip("random offset added to each model's position (fraction of cell size)")]
        [Range(0f, 0.25f)] public float positionJitter = 0.05f;
        [Tooltip("random multiplier on the prefab's scale (min, max)")]
        public Vector2 scaleRange = new Vector2(0.9f, 1.1f);
        [Tooltip("clear border around cell: models are kept inside it")]
        [Range(0f, 0.45f)] public float edgePadding = 0.1f;
        [Tooltip("turn the whole layout by a random angle per tile so tiles don't all look the same")]
        public bool randomLayoutRotation = true;
        public bool randomYRotation = true;
        [Tooltip("random Y rotation snaps to multiples of this many degrees (90 = only 0/90/180/270). 0 = any angle")]
        [Range(0f, 180f)] public float yRotationStep = 90f;

        [Tooltip("optional: each model gets one of these at random in place of 'Material To Replace' (e.g. different leaf colours)")]
        public Material[] randomMaterials;
        [Tooltip("the material the model normally uses for the part to recolour, e.g. the one in the model's Top slot")]
        public Material materialToReplace;
    }

    // multiplies efficiency for each footprint cell with this tag
    [Serializable]
    public class TileBonus
    {
        public TileTag tag;
        public float multiplier = 1.25f;
    }

    // one kind of land
    // create by doing create -> puzzle -> tile type
    [CreateAssetMenu(menuName = "Puzzle/Tile Type", fileName = "NewTile")]
    public class TileType : ScriptableObject
    {
        [SerializeField] private string displayName = "Grass";
        [SerializeField] private Color color = new Color(0.45f, 0.7f, 0.35f);

        [Header("Properties")]
        [SerializeField] private TileTag tags = TileTag.Ground;
        [SerializeField] private bool buildable = true;
        [Tooltip("multiplies the land's fertility (which varies across the map, 0-100%) for buildings that use 'Uses Fertility'. " +
                 "1 = the land's own fertility, 0 = nothing grows (e.g. a scorched crater)")]
        [SerializeField, Range(0f, 2f)] private float fertility = 1f;

        [Header("Resource")]
        [Tooltip("what this tile holds that buildings can harvest, e.g. Wood on a forest. Empty = nothing")]
        [SerializeField] private ResourceType resource;
        [Tooltip("how much a full tile holds (what a fresh tile starts with), e.g. 10 Wood")]
        [SerializeField, Min(0f)] private float resourceAmount;
        [Tooltip("resource regained per tick, up to the full amount (20 ticks = 1 s; 0.0004 = 1 Wood every 125 s). 0 = never regrows")]
        [SerializeField, Min(0f)] private float regrowthPerTick;

        [Header("Models")]
        [SerializeField] private DecorationSettings decorations = new DecorationSettings();
        [Tooltip("what this becomes when a building clears it (forest -> grass) *optional field")]
        [SerializeField] private TileType clearedVersion;

        public string DisplayName => displayName;
        public Color Color => color;
        public TileTag Tags => tags;
        public bool Buildable => buildable;
        public float Fertility => fertility;
        public ResourceType Resource => resource;
        public float ResourceAmount => resource != null ? resourceAmount : 0f;
        public DecorationSettings Decorations => decorations;
        public TileType ClearedVersion => clearedVersion;

        /// <summary>True if this tile holds a harvestable resource (e.g. Wood).</summary>
        public bool HasResource => resource != null && resourceAmount > 0f;
        public float RegrowthPerTick => HasResource ? regrowthPerTick : 0f;
    }
}
