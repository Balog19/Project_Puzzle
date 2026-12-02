using Puzzle.Grid;
using UnityEngine;

namespace Puzzle.Terrain
{
    // draws land as flat mesh covering grid with texture with one pixel per square cell
    // one draw call
    // under the GridView gridline overlay
    // spawned by Game (like GridView) using GameConfig.TerrainMaterial
    // *give that material a white base color like URP Unlit or URP Lit
    public class TerrainView
    {
        private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");   //URP
        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");   //built-in

        private readonly TileMap _tiles;
        private readonly float _colorVariation;
        private readonly float _fertilityShading;
        private readonly Transform _transform;
        private readonly MeshRenderer _renderer;
        private readonly MaterialPropertyBlock _block = new MaterialPropertyBlock();
        private Texture2D _texture;
        private Mesh _mesh;

        /// <param name="colorVariation">changes brightness for cells randomly so it makes it look less flat</param>
        /// <param name="fertilityShading">how much darker buildable land is at 0% fertility (0 = no difference)</param>
        public static TerrainView Create(TileMap tiles, Material material, float heightOffset, float colorVariation,
            float fertilityShading, Transform parent)
        {
            var go = new GameObject("Terrain", typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, true);
            go.transform.SetPositionAndRotation(tiles.Grid.Origin + Vector3.up * heightOffset, Quaternion.identity);

            var renderer = go.GetComponent<MeshRenderer>();
            if (material != null) renderer.sharedMaterial = material;
            else Debug.LogWarning("GameConfig has no terrain material; the terrain won't be visible.");

            return new TerrainView(tiles, colorVariation, fertilityShading, go.transform, renderer);
        }

        private TerrainView(TileMap tiles, float colorVariation, float fertilityShading, Transform transform, MeshRenderer renderer)
        {
            _tiles = tiles;
            _colorVariation = colorVariation;
            _fertilityShading = fertilityShading;
            _transform = transform;
            _renderer = renderer;

            _tiles.Generated += Rebuild;
            _tiles.TileChanged += OnTileChanged;
            if (_tiles.IsReady) Rebuild();
        }

        private void Rebuild()
        {
            GridMap grid = _tiles.Grid;
            int w = grid.Width, h = grid.Height;

            if (_texture == null || _texture.width != w || _texture.height != h)
            {
                if (_texture != null) Object.Destroy(_texture);
                _texture = new Texture2D(w, h, TextureFormat.RGBA32, false)
                {
                    name = "Terrain Tiles",
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp
                };
            }

            var pixels = new Color32[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                pixels[y * w + x] = ColorFor(new Vector2Int(x, y));

            _texture.SetPixels32(pixels);
            _texture.Apply(false);

            BuildMesh(grid);
            ApplyTexture();
        }

        private void OnTileChanged(Vector2Int cell)
        {
            if (_texture == null) return;
            _texture.SetPixel(cell.x, cell.y, ColorFor(cell));
            _texture.Apply(false);
        }

        private Color32 ColorFor(Vector2Int cell)
        {
            TileType tile = _tiles.GetTile(cell);
            Color c = tile != null ? tile.Color : Color.magenta;
            c = ShadeByFertility(c, tile, _tiles.GetLandFertility(cell), _fertilityShading);

            // stable per cell variation
            uint hash = unchecked((uint)(cell.x * 73856093 ^ cell.y * 19349663));
            float t = (hash % 1000) / 999f;
            c *= 1f + (t * 2f - 1f) * _colorVariation;
            c.a = 1f;
            return c;
        }

        /// <summary>
        /// Darkens buildable land (grass, forest) the less fertile it is: full colour at 100%, <paramref name="amount"/>
        /// darker at 0%. Water, rock and craters keep their colour. Shared with SceneryView so the edge matches.
        /// </summary>
        public static Color ShadeByFertility(Color c, TileType tile, float fertility, float amount)
        {
            if (tile == null || !tile.Buildable || amount <= 0f) return c;
            float k = Mathf.Lerp(1f - amount, 1f, Mathf.Clamp01(fertility));
            return new Color(c.r * k, c.g * k, c.b * k, c.a);
        }

        private void BuildMesh(GridMap grid)
        {
            _transform.localScale = Vector3.one;

            if (_mesh == null)
            {
                _mesh = new Mesh { name = "Terrain Quad" };
                _transform.GetComponent<MeshFilter>().sharedMesh = _mesh;
            }

            Vector3 size = grid.WorldSize;
            _mesh.Clear();
            _mesh.vertices = new[]
            {
                new Vector3(0f, 0f, 0f),
                new Vector3(size.x, 0f, 0f),
                new Vector3(0f, 0f, size.z),
                new Vector3(size.x, 0f, size.z)
            };
            _mesh.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) };
            _mesh.triangles = new[] { 0, 2, 1, 2, 3, 1 };
            _mesh.RecalculateNormals();
            _mesh.RecalculateBounds();
        }

        private void ApplyTexture()
        {
            _renderer.GetPropertyBlock(_block);
            _block.SetTexture(BaseMapId, _texture);
            _block.SetTexture(MainTexId, _texture);
            _renderer.SetPropertyBlock(_block);
        }
    }
}
