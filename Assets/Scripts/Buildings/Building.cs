using Puzzle.Economy;
using Puzzle.Population;
using Puzzle.Terrain;
using Puzzle.Transport;
using UnityEngine;

namespace Puzzle.Buildings
{
    /// <summary>
    /// A placed building (like an Actor). Added to the spawned prefab by BuildingSystem; don't add it
    /// by hand. Holds what the building is, where it is, and its optional features.
    /// New building features go here as properties, created by the system that owns them.
    /// </summary>
    public class Building : MonoBehaviour
    {
        /// <summary>The building type.</summary>
        public BuildingData Data { get; private set; }

        /// <summary>Cells this building covers.</summary>
        public RectInt Area { get; private set; }

        /// <summary>How good the land under it is (1 = normal). Production is multiplied by this.</summary>
        public float Efficiency { get; private set; } = 1f;

        /// <summary>Its production, or null if it doesn't produce.</summary>
        public Producer Producer { get; internal set; }

        /// <summary>What it harvests from the land around it (e.g. wood from forest tiles) into its Inventory, or null.</summary>
        public Harvester Harvester { get; internal set; }

        /// <summary>Goods this building holds (what it produced), or null if it holds nothing.</summary>
        public Inventory Inventory { get; internal set; }

        /// <summary>Its running cost, or null if it has none.</summary>
        public Upkeep Upkeep { get; internal set; }

        /// <summary>Its storage collecting, or null if it isn't a storage. Set by SupplySystem.</summary>
        public StorageCollector Storage { get; internal set; }

        /// <summary>Its farm (the fields it works), or null if it isn't a Farmhouse. Set by FarmSystem.</summary>
        public Farm Farm { get; internal set; }

        /// <summary>For a field (Farmland): the Farmhouse working it, or null if it isn't connected to one. Set by FarmSystem.</summary>
        public Building WorkedBy { get; internal set; }

        /// <summary>Its housing, or null if nobody lives here. Set by PopulationSystem.</summary>
        public House House { get; internal set; }

        public string DisplayName => Data != null ? Data.DisplayName : name;

        public bool IsRoad => Data != null && Data.IsRoad;

        internal void Init(BuildingData data, RectInt area, float efficiency)
        {
            Data = data;
            Area = area;
            Efficiency = efficiency;
            name = data.DisplayName;
        }

        /// <summary>World point just above the top-center of the model, e.g. for floating UI.</summary>
        public Vector3 GetTopCenter(float extraHeight = 0f)
        {
            Renderer[] renderers = GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return transform.position + Vector3.up * extraHeight;

            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
            {
                bounds.Encapsulate(renderers[i].bounds);
            }

            return new Vector3(bounds.center.x, bounds.max.y + extraHeight, bounds.center.z);
        }
    }
}
