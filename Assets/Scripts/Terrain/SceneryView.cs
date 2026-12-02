using Puzzle.Grid;
using UnityEngine;

namespace Puzzle.Terrain
{
    /// <summary>
    /// Purely visual land around the playable map, so you never see the void past its edge.
    /// One flat textured mesh (one pixel per cell, like TerrainView) generated with the same TerrainSettings
    /// noise, shifted so it lines up with the map at the edge (painted levels may show a seam there).
    /// It has no tiles, no grid, no trees and no gameplay: nothing can be built or hovered on it.
    /// Spawned by Game when GameConfig.SceneryMargin is above 0; sits just under the playable terrain.
    /// </summary>
    public class SceneryView
    {
        /// <summary>The scenery's extent in world XZ (playable map plus the margin on every side).</summary>
        public Rect Bounds { get; }

        /// <summary>Builds the scenery around <paramref name="grid"/>, <paramref name="margin"/> cells wide on every side.</summary>
        public static SceneryView Create(GridMap grid, TerrainSettings settings, int margin, Material material,
            float colorVariation, float fertilityShading, Transform parent)
        {
            int width = grid.Width + margin * 2;
            int height = grid.Height + margin * 2;

            var types = new TileType[width * height];
            var tags = new TileTag[width * height];
            settings.Generate(width, height, types, tags, noiseOffset: new Vector2Int(-margin, -margin));
            var fertility = new float[width * height];
            settings.GenerateFertility(width, height, fertility, new Vector2Int(-margin, -margin));

            Texture2D texture = BuildTexture(types, fertility, width, height, margin, colorVariation, fertilityShading);
            Vector3 origin = grid.Origin - new Vector3(margin, 0f, margin) * grid.CellSize;
            Vector3 size = new Vector3(width * grid.CellSize, 0f, height * grid.CellSize);

            var go = new GameObject("Scenery", typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, true);
            // Slightly below the playable terrain, which covers it in the middle.
            go.transform.SetPositionAndRotation(origin + Vector3.down * 0.01f, Quaternion.identity);
            go.GetComponent<MeshFilter>().sharedMesh = BuildQuad(size);

            var renderer = go.GetComponent<MeshRenderer>();
            if (material != null) renderer.sharedMaterial = material;
            var block = new MaterialPropertyBlock();
            block.SetTexture("_BaseMap", texture);  // URP
            block.SetTexture("_MainTex", texture);  // built-in
            renderer.SetPropertyBlock(block);

            return new SceneryView(new Rect(origin.x, origin.z, size.x, size.z));
        }

        private SceneryView(Rect bounds)
        {
            Bounds = bounds;
        }

        private static Texture2D BuildTexture(TileType[] types, float[] fertility, int width, int height, int margin,
            float colorVariation, float fertilityShading)
        {
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                name = "Scenery Tiles",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };

            var pixels = new Color32[width * height];
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                TileType tile = types[y * width + x];
                Color c = tile != null ? tile.Color : Color.gray;
                c = TerrainView.ShadeByFertility(c, tile, fertility[y * width + x], fertilityShading);

                // Same per-cell brightness variation as TerrainView, in map coordinates so they match at the edge.
                int cx = x - margin, cy = y - margin;
                uint hash = unchecked((uint)(cx * 73856093 ^ cy * 19349663));
                float t = (hash % 1000) / 999f;
                c *= 1f + (t * 2f - 1f) * colorVariation;
                c.a = 1f;
                pixels[y * width + x] = c;
            }

            texture.SetPixels32(pixels);
            texture.Apply(false);
            return texture;
        }

        private static Mesh BuildQuad(Vector3 size)
        {
            var mesh = new Mesh { name = "Scenery Quad" };
            mesh.vertices = new[]
            {
                new Vector3(0f, 0f, 0f),
                new Vector3(size.x, 0f, 0f),
                new Vector3(0f, 0f, size.z),
                new Vector3(size.x, 0f, size.z)
            };
            mesh.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) };
            mesh.triangles = new[] { 0, 2, 1, 2, 3, 1 };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
