using System.Collections.Generic;
using Puzzle.Buildings;
using Puzzle.Core;
using Puzzle.Terrain;
using UnityEngine;

namespace Puzzle.Loop
{

    [CreateAssetMenu(menuName = "Puzzle/Events/Meteor Shower", fileName = "MeteorShower")]
    public class MeteorShowerEvent : GameEvent
    {
        [SerializeField, Min(1)] private int meteors = 1;
        [SerializeField, Range(0f, 1f)] private float buildingHitChance = 0.7f;
        [SerializeField] private bool canHitRoads;
        [SerializeField, Min(0)] private int burnRadius = 2;
        [SerializeField] private bool preferForest = true;
        [SerializeField] private TileType burntTile;
        [SerializeField] private bool spareWater = true;
        [SerializeField] private bool destroyBuildingsInCrater = true;
        [SerializeField] private GameObject impactEffect;
        [SerializeField, Min(0f)] private float effectLifetime = 5f;

        public override object Begin(GameLoop loop)
        {
            Game game = Game.Instance;
            var targets = new List<Building>();

            for (int i = 0; i < meteors; i++)
            {
                targets.Clear();
                foreach (Building b in game.Buildings.All)
                {
                    if (b != null && (canHitRoads || !b.IsRoad)) targets.Add(b);
                }

                Vector2Int impact;
                if (targets.Count > 0 && loop.Random.NextDouble() < buildingHitChance)
                {
                    Building target = targets[loop.Random.Next(targets.Count)];
                    impact = target.Area.position + target.Area.size / 2;
                    game.Buildings.Remove(target);
                }
                
                else
                {
                    impact = PickLandingSpot(game, loop);
                }

                Debug.Log($"Meteor hit cell {impact}");

                Burn(game, impact);

                if (impactEffect != null)
                {
                    Vector3 position = game.Grid.AreaToWorldCenter(new RectInt(impact, Vector2Int.one));
                    GameObject fx = Instantiate(impactEffect, position, Quaternion.identity);
                    if (effectLifetime > 0f) Destroy(fx, effectLifetime);
                }
            }
            return null;
        }
        private Vector2Int RandomCell(Game game, GameLoop loop)
        {
            int margin = Mathf.Clamp(burnRadius, 0, Mathf.Min(game.Grid.Width, game.Grid.Height) / 2 - 1);
            return new Vector2Int(
                loop.Random.Next(margin, game.Grid.Width - margin),
                loop.Random.Next(margin, game.Grid.Height - margin));
        }
        private Vector2Int PickLandingSpot(Game game, GameLoop loop)
        {
            var random = RandomCell(game, loop);
            if (!preferForest || game.Tiles == null || !game.Tiles.IsReady) return random;

            for (int attempt = 0; attempt < 200; attempt++)
            {
                var cell = RandomCell(game, loop);
                if ((game.Tiles.GetTags(cell) & TileTag.Forest) != 0) return cell;
            }
            return random;   // no forest found
        }

        private void Burn(Game game, Vector2Int center)
        {
            TileMap tiles = game.Tiles;
            if (tiles == null || !tiles.IsReady) return;

            for (int dy = -burnRadius; dy <= burnRadius; dy++)
            for (int dx = -burnRadius; dx <= burnRadius; dx++)
            {
                float edge = burnRadius + 0.5f;
                if (dx * dx + dy * dy > edge * edge) continue;

                var cell = new Vector2Int(center.x + dx, center.y + dy);
                TileTag tags = tiles.GetTags(cell);

                if (spareWater && (tags & TileTag.Water) != 0) continue;
                if (game.Buildings.TryGetAt(cell, out Building inCrater))
                {
                    if (!destroyBuildingsInCrater) continue;
                    game.Buildings.Remove(inCrater);
                }
                if (burntTile != null) tiles.SetTile(cell, burntTile);
                else if ((tags & TileTag.Forest) != 0) tiles.SetResource(cell, 0f);
            }
        }
    }
}