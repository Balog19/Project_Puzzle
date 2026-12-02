using System;
using System.Collections.Generic;
using Puzzle.Buildings;
using Puzzle.Core;
using Puzzle.Economy;
using Puzzle.Player;
using Puzzle.Population;
using Puzzle.Terrain;
using Puzzle.Transport;
using UnityEngine;
using UnityEngine.UIElements;
using Puzzle.Loop;

namespace Puzzle.UI
{
    /// <summary>
    /// The info box for one selected building (layout: UI/Layouts/BuildingInfo.uxml). Created by
    /// SelectionInfoWidget, one per selected building. Floats above its building at a constant size and
    /// lists what the building does, refreshed every frame. To show something new, add a section in
    /// <see cref="BuildSections"/> using <see cref="AddInfoRow"/> or <see cref="AddProgressRow"/>.
    /// </summary>
    public class BuildingInfoPanel : Widget
    {
        /// <summary>The building this box describes.</summary>
        public Building Building { get; }

        private readonly Game _game;
        private readonly VisualTreeAsset _progressRowTemplate;
        private readonly VisualTreeAsset _infoRowTemplate;
        private readonly VisualElement _content;
        private readonly Vector3 _worldAnchor;

        // The rows currently shown, and how to refresh each of them every frame.
        private readonly List<Widget> _rows = new List<Widget>();
        private readonly List<Action> _refreshers = new List<Action>();

        public BuildingInfoPanel(VisualElement root, Building building, Game game, PlayerController player,
            VisualTreeAsset progressRowTemplate, VisualTreeAsset infoRowTemplate, float heightAboveBuilding) : base(root)
        {
            Building = building;
            _game = game;
            _progressRowTemplate = progressRowTemplate;
            _infoRowTemplate = infoRowTemplate;
            _worldAnchor = building.GetTopCenter(heightAboveBuilding);

            Q<Label>("title").text = building.DisplayName;
            _content = Q<VisualElement>("content");
            Q<Button>("close").clicked += () => player.Deselect(building);

            // Rebuild when people move in or out, or when roads/buildings change who reaches this building.
            House house = building.House;
            if (house != null)
            {
                house.ResidentsChanged += OnResidentsChanged;
                OnDispose(() => house.ResidentsChanged -= OnResidentsChanged);
            }
            if (house != null || building.Storage != null)
            {
                game.Supply.Changed += BuildSections;
                OnDispose(() => game.Supply.Changed -= BuildSections);
            }
            // Farmhouses and fields: rebuild when fields are added, removed or reassigned.
            if (building.Data.IsFarmhouse || building.WorkedBy != null || IsField(building))
            {
                game.Farms.Changed += BuildSections;
                OnDispose(() => game.Farms.Changed -= BuildSections);
            }

            BuildSections();
        }

        /// <summary>Called every frame (after the camera moved) to refresh rows and follow the building.</summary>
        public void LateUpdate(Camera camera)
        {
            foreach (Action refresh in _refreshers)
            {
                refresh();
            }

            if (Root.panel != null && camera != null)
            {
                Vector2 position = RuntimePanelUtils.CameraTransformWorldToPanel(Root.panel, _worldAnchor, camera);
                Root.style.left = position.x;
                Root.style.top = position.y;
            }
        }

        public override void Dispose()
        {
            ClearRows();
            base.Dispose();
        }

        // ---------- Sections ----------

        private void BuildSections()
        {
            ClearRows();

            if (Building.Farm != null)
            {
                AddFarmSections(Building.Farm, Building.Producer);
            }
            else if (Building.Producer != null)
            {
                Producer producer = Building.Producer;
                string land = $"{(producer.Efficiency * 100f):0}% speed";
                if (producer.IsTimed)
                {
                    // "Making 1 Wheat (every 0.5s)" with a bar for the current cycle
                    string output = UIFormat.Amounts(producer.OutputPerTick);
                    string seconds = $"{producer.IntervalTicks / (producer.Efficiency * _game.Ticks.TicksPerSecond):0.##}s";
                    AddProgressRow(() => $"Making {output} (every {seconds})", () => producer.Progress);
                }
                else
                {
                    // Real output on the last tick (land efficiency and rule changes).
                    AddInfoRow(() => ("Produces", UIFormat.RatesPerTick(producer.OutputPerTick, "+", producer.LastMultiplier), producer.LastMultiplier <= 0f));
                }
                AddInfoRow(() => ("Land", land, producer.Efficiency < 1f));
            }

            if (IsField(Building))
            {
                Building field = Building;
                AddInfoRow(() => field.WorkedBy != null
                    ? ("Worked by", field.WorkedBy.DisplayName, false)
                    : ("Not connected", "touch a Farmhouse or its fields", true));
                float fertility = AverageFertility(field.Area);
                AddInfoRow(() => ("Fertility", $"{fertility * 100f:0}%", fertility < 0.5f));
            }

            if (Building.Harvester != null)
            {
                Harvester harvester = Building.Harvester;
                string load = UIFormat.Whole(harvester.Amount);
                string seconds = $"{harvester.IntervalTicks / (harvester.Efficiency * _game.Ticks.TicksPerSecond):0.#}s";
                AddProgressRow(() => harvester.IsWaiting
                        ? $"Waiting for {ResourceName(harvester)} to regrow"
                        : $"Cutting {load} {ResourceName(harvester)} (every {seconds})",
                    () => harvester.Progress);
                AddInfoRow(() => ($"{ResourceName(harvester)} in range",
                    $"{UIFormat.Whole(harvester.TotalInRange())} in {harvester.MatchingCells()} tiles",
                    harvester.IsWaiting));
                if (Building.Producer == null)
                {
                    string land = $"{(harvester.Efficiency * 100f):0}% speed";
                    AddInfoRow(() => ("Land", land, harvester.Efficiency < 1f));
                }
            }

            if (Building.Inventory != null)
            {
                Inventory inventory = Building.Inventory;
                AddInfoRow(() => ("Stock", StockText(inventory), false));
            }

            if (Building.Upkeep != null)
            {
                string upkeep = UIFormat.RatesPerTick(Building.Upkeep.CostPerTick, "-");
                AddInfoRow(() => ("Upkeep", upkeep, true));
            }

            StorageCollector storage = Building.Storage;
            if (storage != null)
            {
                AddInfoRow(() => ("Storage", "shared pool", false));
                AddInfoRow(() => ("Collecting", $"{UIFormat.Number(storage.CollectedLastTick)} / tick", false));
                AddLinkRows(_game.Supply.ProducersFor(Building), "Collecting from");
            }

            House house = Building.House;
            if (house != null)
            {
                AddProgressRow(() => $"Residents: {house.ResidentCount} / {house.Capacity}",
                               () => house.Capacity > 0 ? (float)house.ResidentCount / house.Capacity : 0f);

                AddLinkRows(_game.Supply.SuppliersFor(Building), "Supplied by");

                foreach (Person person in house.Residents)
                {
                    AddInfoRow(() => (person.ToString(), ResidentStatus(person),
                        person.IsIncomeBlocked || DeathCountdown(person) >= 0f));                }
            }
        }

        // Farmhouse: its cycle (speed from its fields, so the time is worked out live) and how many fields it has
        private void AddFarmSections(Farm farm, Producer producer)
        {
            BuildingData data = farm.House.Data;
            string fieldName = data.FieldBuilding.DisplayName;
            if (producer != null && producer.IsTimed)
            {
                string output = UIFormat.Amounts(producer.OutputPerTick);
                AddProgressRow(() =>
                {
                    float speed = producer.Efficiency;
                    if (speed <= 0f) return $"No fields: place {fieldName} touching it";
                    return $"Making {output} (every {producer.IntervalTicks / (speed * _game.Ticks.TicksPerSecond):0.##}s)";
                }, () => producer.Progress);
            }
            AddInfoRow(() => ("Fields", $"{farm.Fields.Count} / {data.MaxFields}  ·  {farm.AverageFertility * 100f:0}% fertile",
                farm.Fields.Count == 0));
            if (producer != null)
                AddInfoRow(() => ("Speed", $"{producer.Efficiency * 100f:0}%", producer.Efficiency < 1f));
        }

        // a field type of any Farmhouse in the game (e.g. Farmland)
        private bool IsField(Building building)
        {
            foreach (BuildingData data in _game.Config.Buildings)
            {
                if (data != null && data.FieldBuilding == building.Data) return true;
            }
            return false;
        }

        private float AverageFertility(RectInt area)
        {
            float sum = 0f;
            int count = 0;
            foreach (Vector2Int cell in area.allPositionsWithin)
            {
                sum += _game.Tiles.GetFertility(cell);
                count++;
            }
            return count > 0 ? sum / count : 0f;
        }

        /// <summary>One row per linked building ("Supplied by Farmland   5 roads"), or a warning if there are none.</summary>
        private void AddLinkRows(IReadOnlyList<Link> links, string label)
        {
            if (links.Count == 0)
            {
                int max = _game.Supply.MaxDistance;
                AddInfoRow(() => (label, $"nothing within {max} roads", true));
                return;
            }

            foreach (Link link in links)
            {
                string name = link.Building.DisplayName;
                string distance = $"{link.RoadDistance} road{(link.RoadDistance == 1 ? "" : "s")}";
                AddInfoRow(() => ($"{label} {name}", distance, false));
            }
        }

        private static string ResourceName(Harvester harvester) =>
            harvester.Resource != null ? harvester.Resource.DisplayName : harvester.Tag.ToString();

        /// <summary>"23 Wheat, 4 Wood", or "empty".</summary>
        private static string StockText(Inventory inventory)
        {
            var parts = new List<string>();
            foreach (var pair in inventory.Contents)
            {
                parts.Add($"{UIFormat.Whole(pair.Value)} {pair.Key.DisplayName}");
            }
            return parts.Count > 0 ? string.Join(", ", parts) : "empty";
        }

        /// <summary>"Fed, +0.04 Money / tick" or "Starving, +0 Money / tick".</summary>
        private string ResidentStatus(Person person)
        {
            var status = new List<string>();
            float secondsLeft = DeathCountdown(person);
            if (secondsLeft >= 0f) status.Add($"dies in {GameLoop.FormatTime(secondsLeft)}");

            string money = _game.Config.Money != null ? _game.Config.Money.DisplayName : "Money";
            status.Add($"{UIFormat.SignedRate(person.IncomePerTick(_game.Config))} {money} / tick");
            return string.Join(", ", status);
        }
        private static float DeathCountdown(Person person)
        {
            GameLoop loop = GameLoop.Instance;
            return loop != null && loop.Survival != null ? loop.Survival.SecondsLeft(person) : -1f;
        }

        private void OnResidentsChanged(House house) => BuildSections();

        // ---------- Rows ----------

        /// <summary>Adds a "Label ..... Value" row; <paramref name="read"/> is called every frame.</summary>
        private void AddInfoRow(Func<(string label, string value, bool negative)> read)
        {
            var row = new InfoRowWidget(Spawn(_infoRowTemplate, _content));
            Action refresh = () =>
            {
                var (label, value, negative) = read();
                row.Set(label, value, negative);
            };

            refresh();
            _rows.Add(row);
            _refreshers.Add(refresh);
        }

        /// <summary>Adds a label + bar row; both functions are called every frame.</summary>
        private void AddProgressRow(Func<string> text, Func<float> progress)
        {
            var row = new ProgressRowWidget(Spawn(_progressRowTemplate, _content));
            Action refresh = () => row.Set(text(), progress());

            refresh();
            _rows.Add(row);
            _refreshers.Add(refresh);
        }

        private void ClearRows()
        {
            foreach (Widget row in _rows)
            {
                row.Root.RemoveFromHierarchy();
                row.Dispose();
            }
            _rows.Clear();
            _refreshers.Clear();
        }
    }
}
