using System;
using UnityEngine;

namespace Puzzle.Terrain
{
    // how the land is made (was the TerrainGenerator component; now an asset referenced by GameConfig)
    // create via create -> puzzle -> terrain settings
    // picks tiletype per cell
    // two noise maps height and moisture check against a list of ordered rules and then scatter overlays (the veins of ore),
    // and u can add a custom map level on top for aesthetics
    // for the puzzle levels put the river/mountains/slats where we want them and leave the rest transparent
    // a painted level (Level Painter) replaces all of this when assigned and the same size as the grid
    [CreateAssetMenu(menuName = "Puzzle/Terrain Settings", fileName = "TerrainSettings")]
    public class TerrainSettings : ScriptableObject
    {
        [Serializable]
        public class Rule
        {
            public TileType tile;
            public Vector2 heightRange = new Vector2(0f, 1f);
            public Vector2 moistureRange = new Vector2(0f, 1f);
        }

        [Serializable]
        public class Overlay
        {
            public TileType tile;
            [Tooltip("only tiles that can be replaced (empty = any)")]
            public TileType[] canReplace;
            public float noiseScale = 0.25f;
            [Range(0f, 1f)] public float threshold = 0.75f;
        }

        [Serializable]
        public class ColorMapping
        {
            public Color color = Color.blue;
            [Tooltip("leave empty to keep the generated tile and only add the tags (ex: paint slots)")]
            public TileType tile;
            public TileTag extraTags;
        }

        [Header("Painted level (Level Painter)")]
        [Tooltip("if set, this level is loaded exactly as painted instead of generating terrain")]
        [SerializeField] private LevelData level;

        [Header("custom level (optional)")]
        [Tooltip("import with read/write on, compression None, filter point. 1 pixel = 1 cell (stretched to fit)")]
        [SerializeField] private Texture2D levelMap;
        [SerializeField] private ColorMapping[] colorMappings;
        [SerializeField, Range(0f, 0.5f)] private float colorTolerance = 0.1f;

        [Header("Seed/Levels")]
        [SerializeField] private int seed = 1234;
        [SerializeField] private bool randomizeSeed;
        [SerializeField] private float heightScale = 0.06f;
        [SerializeField] private float moistureScale = 0.09f;
        [SerializeField, Range(1, 6)] private int octaves = 3;
        [Tooltip("checked top to bottom and first match wins (noise mostly lands between 0.3 and 0.7)")]
        [SerializeField] private Rule[] rules;
        [Tooltip("used when no rule matches (*required)")]
        [SerializeField] private TileType fallback;
        [SerializeField] private Overlay[] overlays;

        [Header("Fertility")]
        [Tooltip("how big the fertile / poor patches are: smaller = bigger, smoother gradients across the world " +
                 "(0.02 = roughly one rich and one poor region across a 60-tile map)")]
        [SerializeField, Range(0.005f, 0.2f)] private float fertilityScale = 0.02f;
        [Tooltip("snap fertility to this many even levels (5 = 0/25/50/75/100%). 0 = smooth, any value 0-100%")]
        [SerializeField, Min(0)] private int fertilitySteps;

        [Header("Decorations")]
        [Tooltip("seed for where trees/rocks go, so the same level always looks the same")]
        [SerializeField] private int decorationSeed = 777;

        [NonSerialized] private int _lastSeed;
        [NonSerialized] private float[] _fertilitySorted; // the playable map's raw fertility noise, for the scenery to match

        public LevelData Level { get => level; set => level = value; }
        public TileType Fallback => fallback;
        public int DecorationSeed => decorationSeed;

        private static readonly Vector2Int[] Neighbours =
            { Vector2Int.up, Vector2Int.down, Vector2Int.left, Vector2Int.right };

        // fills in both arrays and indexed y * width + x
        // noiseOffset shifts where the noise is sampled: the scenery around the map passes (-margin, -margin)
        // so its land lines up with the playable map's (it also skips the painted level and level map)
        public void Generate(int width, int height, TileType[] types, TileTag[] extraTags, bool ignoreLevel = false,
            Vector2Int noiseOffset = default)
        {
            bool scenery = noiseOffset != Vector2Int.zero;
            if (scenery) ignoreLevel = true;

            if (fallback == null) Debug.LogError("TerrainSettings: assign a Fallback tile", this);
            if (!ignoreLevel && level != null)
            {
                if (level.Matches(width, height))
                {
                    level.CopyTo(types, extraTags, fallback);
                    TagShores(width, height, types, extraTags);
                    return;
                }
                Debug.LogWarning($"TerrainSettings: level '{level.name}' is {level.Width}x{level.Height} but the grid is {width}x{height}. generating terrain instead", this);
            }

            // the scenery reuses the playable map's seed so the two line up, even with a randomized seed
            int usedSeed = !randomizeSeed ? seed : scenery ? _lastSeed : UnityEngine.Random.Range(int.MinValue, int.MaxValue);
            if (!scenery) _lastSeed = usedSeed;
            var rng = new System.Random(usedSeed);
            Vector2 heightOffset = RandomOffset(rng);
            Vector2 moistureOffset = RandomOffset(rng);

            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int i = y * width + x;
                int nx = x + noiseOffset.x, ny = y + noiseOffset.y;
                float h = Fractal(nx, ny, heightScale, heightOffset);
                float m = Fractal(nx, ny, moistureScale, moistureOffset);
                types[i] = Pick(h, m);
                extraTags[i] = TileTag.None;
            }

            if (overlays != null)
            {
                foreach (Overlay o in overlays)
                {
                    if (o == null || o.tile == null) continue;
                    Vector2 offset = RandomOffset(rng);
                    for (int y = 0; y < height; y++)
                    for (int x = 0; x < width; x++)
                    {
                        int i = y * width + x;
                        if (!CanReplace(o, types[i])) continue;
                        float ox = x + noiseOffset.x, oy = y + noiseOffset.y;
                        if (Mathf.PerlinNoise(ox * o.noiseScale + offset.x, oy * o.noiseScale + offset.y) >= o.threshold)
                            types[i] = o.tile;
                    }
                }
            }

            if (levelMap != null && !scenery) ApplyLevelMap(width, height, types, extraTags);

            TagShores(width, height, types, extraTags);
        }

        // fills in each cell's land fertility (0-1), indexed y * width + x: big smooth gradients from low-frequency noise,
        // spread out evenly so there is as much land at 10% as at 90% (each value is replaced by how much of the
        // playable map is below it). the scenery passes noiseOffset like Generate and reuses the playable map's
        // spread, so the gradient carries on past the edge.
        public void GenerateFertility(int width, int height, float[] into, Vector2Int noiseOffset = default)
        {
            bool scenery = noiseOffset != Vector2Int.zero;
            int usedSeed = randomizeSeed ? _lastSeed : seed;
            var rng = new System.Random(unchecked(usedSeed * 31 + 0x51ED));
            Vector2 offset = RandomOffset(rng);

            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                float nx = x + noiseOffset.x, ny = y + noiseOffset.y;
                float a = Mathf.PerlinNoise(nx * fertilityScale + offset.x, ny * fertilityScale + offset.y);
                float b = Mathf.PerlinNoise(nx * fertilityScale * 2f + offset.y, ny * fertilityScale * 2f + offset.x);
                into[y * width + x] = (a * 2f + b) / 3f;
            }

            if (!scenery || _fertilitySorted == null)
            {
                _fertilitySorted = (float[])into.Clone();
                Array.Sort(_fertilitySorted);
            }

            int last = _fertilitySorted.Length - 1;
            for (int i = 0; i < into.Length; i++)
            {
                int rank = Array.BinarySearch(_fertilitySorted, into[i]);
                if (rank < 0) rank = ~rank;
                float f = last > 0 ? Mathf.Clamp01((float)rank / last) : 1f;
                if (fertilitySteps > 1) f = Mathf.Round(f * (fertilitySteps - 1)) / (fertilitySteps - 1);
                into[i] = f;
            }
        }

        private TileType Pick(float h, float m)
        {
            if (rules != null)
            {
                foreach (Rule r in rules)
                {
                    if (r == null || r.tile == null) continue;
                    if (h >= r.heightRange.x && h <= r.heightRange.y &&
                        m >= r.moistureRange.x && m <= r.moistureRange.y)
                        return r.tile;
                }
            }
            return fallback;
        }

        private static bool CanReplace(Overlay o, TileType current)
        {
            if (o.canReplace == null || o.canReplace.Length == 0) return true;
            foreach (TileType t in o.canReplace)
                if (t == current) return true;
            return false;
        }

        private void ApplyLevelMap(int width, int height, TileType[] types, TileTag[] extraTags)
        {
            if (!levelMap.isReadable)
            {
                Debug.LogError("TerrainSettings: turn on read/write in the level map's import settings", levelMap);
                return;
            }

            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                Color c = levelMap.GetPixel(x * levelMap.width / width, y * levelMap.height / height);
                if (c.a < 0.5f) continue;   // transparent = keep generated tile

                foreach (ColorMapping mapping in colorMappings)
                {
                    if (mapping == null || !Close(c, mapping.color)) continue;
                    int i = y * width + x;
                    if (mapping.tile != null) types[i] = mapping.tile;
                    extraTags[i] |= mapping.extraTags;
                    break;
                }
            }
        }

        private static void TagShores(int width, int height, TileType[] types, TileTag[] extraTags)
        {
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int i = y * width + x;
                if (IsWater(types[i])) continue;

                foreach (Vector2Int d in Neighbours)
                {
                    int nx = x + d.x, ny = y + d.y;
                    if (nx < 0 || ny < 0 || nx >= width || ny >= height) continue;
                    if (IsWater(types[ny * width + nx]))
                    {
                        extraTags[i] |= TileTag.Shore;
                        break;
                    }
                }
            }
        }

        private static bool IsWater(TileType t) => t != null && (t.Tags & TileTag.Water) != 0;

        private bool Close(Color a, Color b) =>
            Mathf.Abs(a.r - b.r) <= colorTolerance &&
            Mathf.Abs(a.g - b.g) <= colorTolerance &&
            Mathf.Abs(a.b - b.b) <= colorTolerance;

        private float Fractal(int x, int y, float scale, Vector2 offset)
        {
            float sum = 0f, amplitude = 1f, frequency = scale, total = 0f;
            for (int o = 0; o < octaves; o++)
            {
                sum += Mathf.PerlinNoise(x * frequency + offset.x, y * frequency + offset.y) * amplitude;
                total += amplitude;
                amplitude *= 0.5f;
                frequency *= 2f;
            }
            return sum / total;
        }

        private static Vector2 RandomOffset(System.Random rng) =>
            new Vector2((float)rng.NextDouble() * 10000f, (float)rng.NextDouble() * 10000f);
    }
}
