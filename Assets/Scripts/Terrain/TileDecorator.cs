using System.Collections.Generic;
using Puzzle.Grid;
using UnityEngine;

namespace Puzzle.Terrain
{
    /// <summary>
    /// One spawned model on a tile (e.g. a tree), plus everything needed to swap it for a damaged
    /// version and back: where it stands, its size, its leaf colour and the model it started as.
    /// </summary>
    public class TileDecoration
    {
        /// <summary>The model currently shown, or null when the tree is gone.</summary>
        public GameObject Model { get; internal set; }

        /// <summary>The scale it was spawned at (used when shrinking tiles without damage models).</summary>
        public Vector3 BaseScale { get; }

        /// <summary>0 = full model, 1+ = damage stages, -1 = nothing shown.</summary>
        public int Stage { get; internal set; }

        internal GameObject FullPrefab { get; }
        internal Vector3 Position { get; }
        /// <summary>The random turn only; each model's own root rotation is added when it spawns.</summary>
        internal Quaternion Rotation { get; }
        /// <summary>The random size (1 = as modelled); multiplied with each model's own root scale.</summary>
        internal float SizeFactor { get; }
        internal Material Material { get; }
        internal Transform Parent { get; }

        internal TileDecoration(GameObject model, GameObject fullPrefab, Vector3 position, Quaternion rotation,
            float sizeFactor, Material material, Transform parent)
        {
            Model = model;
            BaseScale = model.transform.localScale;
            FullPrefab = fullPrefab;
            Position = position;
            Rotation = rotation;
            SizeFactor = sizeFactor;
            Material = material;
            Parent = parent;
            Stage = 0;
        }
    }

    // spawns models like trees on a tile from tiletype's decorationsettings
    // every tile gets the same number of models, spaced evenly around the tile centre
    // (e.g. 3 trees in a triangle) with a little randomness in position, size and rotation
    // seeded per cell so same level always looks the same
    //
    // as the tile's resource is used up (e.g. wood on a forest), trees step down through the damage models (full -> 75 -> 50 -> 25 -> gone)
    // one step at a time, in a seeded shuffled order per tile, so the trees don't all change together.
    // tiles without damage models shrink their models instead.
    // plain helper owned by TileMap (seed comes from TerrainSettings)
    public class TileDecorator
    {
        private const int DamageOrderSalt = 0x5bd1e995;

        private readonly int _seed;
        private readonly List<int> _order = new List<int>();
        private readonly List<int> _levels = new List<int>();

        public TileDecorator(int seed)
        {
            _seed = seed;
        }

        public void Decorate(TileMap map, Vector2Int cell, List<TileDecoration> into, Transform parent)
        {
            TileType type = map.GetTile(cell);
            if (type == null) return;

            DecorationSettings d = type.Decorations;
            if (d == null || d.prefabs == null || d.prefabs.Length == 0 || d.count <= 0) return;

            var rng = new System.Random(Hash(_seed, cell));

            GridMap grid = map.Grid;
            float size = grid.CellSize;
            float limit = size * (0.5f - d.edgePadding);
            float radius = d.count > 1 ? d.spread * size : 0f;
            float jitter = d.positionJitter * size;
            float baseAngle = d.randomLayoutRotation ? Range(rng, 0f, 360f) : 90f;
            Vector3 center = grid.CellToWorldCenter(cell);

            for (int k = 0; k < d.count; k++)
            {
                float angle = (baseAngle + k * 360f / d.count) * Mathf.Deg2Rad;
                var p = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
                p += new Vector2(Range(rng, -jitter, jitter), Range(rng, -jitter, jitter));
                p.x = Mathf.Clamp(p.x, -limit, limit);
                p.y = Mathf.Clamp(p.y, -limit, limit);

                GameObject prefab = d.prefabs[rng.Next(d.prefabs.Length)];
                float yaw = Range(rng, 0f, 360f);
                if (d.yRotationStep > 0f) yaw = Mathf.Floor(yaw / d.yRotationStep) * d.yRotationStep;
                float scale = Range(rng, d.scaleRange.x, d.scaleRange.y);
                Material material = PickMaterial(rng, d.randomMaterials);
                if (prefab == null) continue;

                Vector3 position = center + new Vector3(p.x, 0f, p.y);
                Quaternion rotation = d.randomYRotation ? Quaternion.Euler(0f, yaw, 0f) : Quaternion.identity;
                GameObject model = Spawn(prefab, position, rotation, scale, parent);
                if (material != null) ReplaceMaterial(model, d.materialToReplace, material);
                into.Add(new TileDecoration(model, prefab, position, rotation, scale, material, parent));
            }
        }

        /// <summary>
        /// Shows a tile's models for how full it is (0-1, e.g. 7 of 10 Wood = 0.7). With damage models, each tree is at a
        /// stage worked out from the tile's shuffled damage order; otherwise models shrink (hidden at 0).
        /// </summary>
        public void ApplyFullness(TileType type, Vector2Int cell, List<TileDecoration> trees, float fullness)
        {
            if (type == null || trees == null || trees.Count == 0) return;

            DecorationSettings d = type.Decorations;
            int damageModels = d?.damageStages != null ? d.damageStages.Length : 0;
            if (damageModels == 0)
            {
                Shrink(trees, fullness);
                return;
            }

            // each tree has (damage models + 1) steps to go from full to gone
            int stepsPerTree = damageModels + 1;
            int total = trees.Count * stepsPerTree;
            int steps = Mathf.Clamp(Mathf.CeilToInt((1f - fullness) * total - 0.0001f), 0, total);
            if (fullness > 0f) steps = Mathf.Min(steps, total - 1); // something stays until it's fully used up

            BuildDamageOrder(cell, trees.Count, stepsPerTree);
            _levels.Clear();
            for (int t = 0; t < trees.Count; t++) _levels.Add(0);
            for (int s = 0; s < steps; s++) _levels[_order[s]]++;

            for (int t = 0; t < trees.Count; t++)
            {
                int level = _levels[t];
                SetStage(trees[t], level >= stepsPerTree ? -1 : level, d);
            }
        }

        // the order the trees on this tile lose steps in: each tree's index appears once per step, shuffled
        // with a seed per cell so it's always the same (harvesting walks forward, regrowth walks back)
        private void BuildDamageOrder(Vector2Int cell, int trees, int stepsPerTree)
        {
            _order.Clear();
            for (int t = 0; t < trees; t++)
            for (int s = 0; s < stepsPerTree; s++)
                _order.Add(t);

            var rng = new System.Random(Hash(_seed ^ DamageOrderSalt, cell));
            for (int i = _order.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (_order[i], _order[j]) = (_order[j], _order[i]);
            }
        }

        // swaps a tree's model for the one at this stage (0 = full, 1+ = damaged, -1 = gone)
        private static void SetStage(TileDecoration tree, int stage, DecorationSettings d)
        {
            if (tree.Stage == stage && (stage < 0 || tree.Model != null)) return;

            if (tree.Model != null) Object.Destroy(tree.Model);
            tree.Model = null;
            tree.Stage = stage;
            if (stage < 0) return;

            GameObject prefab = stage == 0 ? tree.FullPrefab : d.damageStages[stage - 1];
            if (prefab == null) return;

            GameObject model = Spawn(prefab, tree.Position, tree.Rotation, tree.SizeFactor, tree.Parent);
            if (tree.Material != null) ReplaceMaterial(model, d.materialToReplace, tree.Material);
            tree.Model = model;
        }

        // turns and scales on top of the model's own root transform: a Blender FBX with a single object keeps its
        // "lay it flat" -90 X rotation, scale and height on the root, so replacing them would tip it over or sink it
        private static GameObject Spawn(GameObject prefab, Vector3 position, Quaternion turn, float size, Transform parent)
        {
            position.y += prefab.transform.position.y * size; // height above the ground as modelled; x/z stay centred
            GameObject model = Object.Instantiate(prefab, position, turn * prefab.transform.rotation, parent);
            model.transform.localScale = prefab.transform.localScale * size;
            return model;
        }

        private static void Shrink(List<TileDecoration> trees, float fullness)
        {
            foreach (TileDecoration tree in trees)
            {
                if (tree.Model == null) continue;
                tree.Model.SetActive(fullness > 0.001f);
                tree.Model.transform.localScale = tree.BaseScale * fullness;
            }
        }

        private static Material PickMaterial(System.Random rng, Material[] materials) =>
            materials != null && materials.Length > 0 ? materials[rng.Next(materials.Length)] : null;

        // swaps every use of one material on the model (e.g. the leaves) for another;
        // shared materials, so no copies are made and the trees still batch
        private static void ReplaceMaterial(GameObject model, Material from, Material to)
        {
            if (from == null) return;
            foreach (Renderer renderer in model.GetComponentsInChildren<Renderer>())
            {
                Material[] materials = renderer.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < materials.Length; i++)
                {
                    if (materials[i] != from) continue;
                    materials[i] = to;
                    changed = true;
                }
                if (changed) renderer.sharedMaterials = materials;
            }
        }

        private static float Range(System.Random rng, float min, float max) =>
            min + (float)rng.NextDouble() * (max - min);

        private static int Hash(int seed, Vector2Int cell)
        {
            unchecked
            {
                int h = seed;
                h = h * 31 + cell.x * 73856093;
                h = h * 31 + cell.y * 19349663;
                return h;
            }
        }
    }
}
