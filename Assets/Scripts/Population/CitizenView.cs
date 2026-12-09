using System.Collections.Generic;
using Puzzle.Buildings;
using Puzzle.Core;
using Puzzle.Loop;
using Puzzle.Terrain;
using UnityEngine;

namespace Puzzle.Population
{
    /// <summary>
    /// Purely cosmetic: one little capsule per citizen wandering around near the buildings, coloured by how that
    /// person is doing (settings under "Citizens (cosmetic)" in the GameConfig):
    /// green = housed and every need met, yellow = a need unmet but not in danger yet,
    /// orange = death countdown running, red = homeless or about to die.
    /// Housed people wander near their home; homeless people drift around the town. Changes no game rules.
    /// Created by Game on a "Citizens" child object.
    /// </summary>
    public class CitizenView : MonoBehaviour
    {
        private enum Mood { Happy, Unhappy, Starving, Dying }

        private class Walker
        {
            public Transform Transform;
            public Renderer Renderer;
            public Vector3 Target;
            public bool Moving;
            public float Wait;
            public float Speed;
            public float Phase;
            public Mood Mood = (Mood)(-1);
        }

        private const int TargetTries = 10;

        private Game _game;
        private GameConfig _config;
        private Material[] _materials;
        private readonly Dictionary<Person, Walker> _walkers = new Dictionary<Person, Walker>();
        private readonly List<Person> _gone = new List<Person>();

        /// <summary>How many walkers are out right now (one per citizen).</summary>
        public int Count => _walkers.Count;

        public static CitizenView Create(Game game, Transform parent)
        {
            var view = parent.gameObject.AddComponent<CitizenView>();
            view._game = game;
            view._config = game.Config;
            view.CreateMaterials();
            return view;
        }

        private void CreateMaterials()
        {
            Color[] colors = _config.CitizenColors;
            _materials = new Material[colors.Length];
            Material source = _config.CitizenMaterial;
            Shader shader = source == null ? Shader.Find("Universal Render Pipeline/Lit") : null;
            for (int i = 0; i < colors.Length; i++)
            {
                Material m = source != null ? new Material(source) : new Material(shader);
                m.name = "Citizen " + (Mood)i;
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", colors[i]);
                if (m.HasProperty("_Color")) m.SetColor("_Color", colors[i]);
                _materials[i] = m;
            }
        }

        private void OnDestroy()
        {
            if (_materials == null) return;
            foreach (Material m in _materials)
            {
                if (m != null) Destroy(m);
            }
        }

        /// <summary>The walker's world position for a person (for tests/debug), or null if they have none.</summary>
        public Vector3? PositionOf(Person person) =>
            _walkers.TryGetValue(person, out Walker w) ? w.Transform.position : (Vector3?)null;

        /// <summary>The walker's colour index for a person (0 green .. 3 red), or -1 if they have none.</summary>
        public int MoodOf(Person person) => _walkers.TryGetValue(person, out Walker w) ? (int)w.Mood : -1;

        private void Update()
        {
            if (_game == null || _game.Population == null) return;
            Reconcile();

            float dt = Time.deltaTime;
            foreach (var pair in _walkers)
            {
                Person person = pair.Key;
                Walker walker = pair.Value;
                SetMood(walker, MoodFor(person));
                if (dt > 0f) Walk(person, walker, dt);
            }
        }

        // ---------- People in / out ----------

        private void Reconcile()
        {
            IReadOnlyList<Person> people = _game.Population.People;
            foreach (Person person in people)
            {
                if (!_walkers.ContainsKey(person)) _walkers[person] = Spawn(person);
            }

            if (_walkers.Count == people.Count) return;
            _gone.Clear();
            var alive = new HashSet<Person>(people);
            foreach (Person person in _walkers.Keys)
            {
                if (!alive.Contains(person)) _gone.Add(person);
            }
            foreach (Person person in _gone)
            {
                Destroy(_walkers[person].Transform.gameObject);
                _walkers.Remove(person);
            }
        }

        private Walker Spawn(Person person)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            go.name = person.ToString();
            Destroy(go.GetComponent<Collider>()); // never block clicks
            go.transform.SetParent(transform, false);
            Vector2 size = _config.CitizenSize;
            go.transform.localScale = new Vector3(size.x, size.y * 0.5f, size.x); // a unit capsule is 2 tall

            var renderer = go.GetComponent<Renderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            var walker = new Walker
            {
                Transform = go.transform,
                Renderer = renderer,
                Speed = _config.CitizenSpeed * Random.Range(0.75f, 1.25f),
                Phase = Random.value * 10f,
                Wait = Random.Range(0f, 1.5f),
            };

            // start at home (or somewhere in town) and pick a spot from there
            Vector3 start = TryPickTarget(person, out Vector3 spot) ? spot : Anchor(person);
            walker.Transform.position = Ground(start);
            walker.Target = walker.Transform.position;
            return walker;
        }

        // ---------- Mood ----------

        private Mood MoodFor(Person person)
        {
            if (!person.IsHoused) return Mood.Dying;

            GameLoop loop = GameLoop.Instance;
            float secondsLeft = loop != null && loop.Survival != null ? loop.Survival.SecondsLeft(person) : -1f;
            if (secondsLeft >= 0f)
                return secondsLeft < _config.CitizenDyingWarningSeconds ? Mood.Dying : Mood.Starving;

            foreach (NeedState need in person.Needs)
            {
                if (!need.IsMet) return Mood.Unhappy;
            }
            return Mood.Happy;
        }

        private void SetMood(Walker walker, Mood mood)
        {
            if (walker.Mood == mood) return;
            walker.Mood = mood;
            walker.Renderer.sharedMaterial = _materials[Mathf.Clamp((int)mood, 0, _materials.Length - 1)];
        }

        // ---------- Walking ----------

        private void Walk(Person person, Walker walker, float dt)
        {
            Transform t = walker.Transform;
            float cell = _game.Grid.CellSize;

            if (!walker.Moving)
            {
                walker.Wait -= dt;
                SetHeight(t, 0f);
                if (walker.Wait > 0f) return;
                if (TryPickTarget(person, out Vector3 target))
                {
                    // far from where they belong now (just moved into a house across the map): pop over there
                    // instead of a minutes-long walk
                    if ((target - t.position).magnitude > (_config.CitizenWanderRadius * 2 + 2) * cell)
                    {
                        t.position = Ground(target);
                        walker.Wait = Random.Range(0.5f, 2.5f);
                        return;
                    }

                    walker.Target = Ground(target);
                    walker.Moving = true;
                }
                else walker.Wait = 1f; // nowhere to go right now; try again soon
                return;
            }

            Vector3 position = t.position;
            position.y = walker.Target.y;
            Vector3 toTarget = walker.Target - position;
            float step = walker.Speed * cell * dt;
            if (toTarget.magnitude <= step)
            {
                position = walker.Target;
                walker.Moving = false;
                walker.Wait = Random.Range(0.5f, 2.5f);
            }
            else
            {
                position += toTarget.normalized * step;
                t.rotation = Quaternion.LookRotation(new Vector3(toTarget.x, 0f, toTarget.z));
            }
            t.position = position;

            walker.Phase += dt * walker.Speed * 25f;
            SetHeight(t, walker.Moving ? Mathf.Abs(Mathf.Sin(walker.Phase)) * _config.CitizenSize.y * 0.12f : 0f);
        }

        // feet on the ground plus a little bob
        private void SetHeight(Transform t, float bob)
        {
            Vector3 p = t.position;
            p.y = _game.Grid.Origin.y + _config.CitizenSize.y * 0.5f + bob;
            t.position = p;
        }

        private Vector3 Ground(Vector3 point)
        {
            point.y = _game.Grid.Origin.y + _config.CitizenSize.y * 0.5f;
            return point;
        }

        // a random point in a walkable cell near home (or near a random building when homeless)
        private bool TryPickTarget(Person person, out Vector3 target)
        {
            RectInt around = AnchorArea(person, out bool found);
            target = default;
            if (!found) return false;

            int r = _config.CitizenWanderRadius;
            for (int i = 0; i < TargetTries; i++)
            {
                var cell = new Vector2Int(
                    Random.Range(around.xMin - r, around.xMax + r),
                    Random.Range(around.yMin - r, around.yMax + r));
                if (!IsWalkable(cell)) continue;

                float size = _game.Grid.CellSize;
                target = _game.Grid.CellToWorldCorner(cell) +
                         new Vector3(Random.Range(0.15f, 0.85f) * size, 0f, Random.Range(0.15f, 0.85f) * size);
                return true;
            }
            return false;
        }

        private Vector3 Anchor(Person person)
        {
            RectInt area = AnchorArea(person, out bool found);
            return found ? _game.Grid.AreaToWorldCenter(area)
                         : _game.Grid.CellToWorldCenter(new Vector2Int(_game.Grid.Width / 2, _game.Grid.Height / 2));
        }

        // home for the housed; a random non-road building for the homeless (they hang around the town)
        private RectInt AnchorArea(Person person, out bool found)
        {
            if (person.IsHoused && person.Home.Building != null)
            {
                found = true;
                return person.Home.Building.Area;
            }

            IReadOnlyList<Building> all = _game.Buildings.All;
            for (int i = 0; i < 5 && all.Count > 0; i++)
            {
                Building b = all[Random.Range(0, all.Count)];
                if (b == null || b.IsRoad) continue;
                found = true;
                return b.Area;
            }
            if (all.Count > 0 && all[0] != null)
            {
                found = true;
                return all[0].Area;
            }

            // no buildings yet: wander around the middle of the map
            found = true;
            return new RectInt(_game.Grid.Width / 2, _game.Grid.Height / 2, 1, 1);
        }

        // inside the map, not water or rock, and either empty or a road
        private bool IsWalkable(Vector2Int cell)
        {
            if (cell.x < 0 || cell.y < 0 || cell.x >= _game.Grid.Width || cell.y >= _game.Grid.Height) return false;
            if (_game.Tiles != null && _game.Tiles.IsReady &&
                (_game.Tiles.GetTags(cell) & (TileTag.Water | TileTag.Rock)) != 0) return false;
            if (_game.Buildings.TryGetAt(cell, out Building building) && !building.IsRoad) return false;
            return true;
        }
    }
}
