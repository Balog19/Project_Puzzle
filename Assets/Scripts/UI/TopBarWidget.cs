using System.Collections.Generic;
using Puzzle.Core;
using Puzzle.Economy;
using UnityEngine;
using UnityEngine.UIElements;

namespace Puzzle.UI
{
    /// <summary>
    /// The bar across the top of the screen (layout: UI/Layouts/TopBar.uxml). Fixed columns so numbers stay put:
    /// population first, then one column per resource in the GameConfig (from the ResourceCounter template).
    /// Each column shows its main value on top and an always-present detail line underneath, filled only when
    /// there's something to say: starving people, goods still sitting in buildings, net change per second (made minus eaten; Money: taxes minus upkeep).
    /// </summary>
    public class TopBarWidget : Widget
    {
        private const string NegativeClass = "label--negative";

        private struct Counter
        {
            public Label Value;
            public Label Detail;
        }

        private readonly Game _game;
        private readonly Label _population;
        private readonly Label _populationDetail;
        private readonly Dictionary<ResourceType, Counter> _counters = new Dictionary<ResourceType, Counter>();

        public TopBarWidget(VisualElement root, Game game, VisualTreeAsset counterTemplate) : base(root)
        {
            _game = game;
            _population = Q<Label>("population");
            _populationDetail = Q<Label>("population-detail");

            VisualElement resourceList = Q<VisualElement>("resources");
            foreach (ResourceAmount entry in game.Config.Resources)
            {
                if (entry.Type == null || _counters.ContainsKey(entry.Type)) continue;

                VisualElement column = Spawn(counterTemplate, resourceList);
                column.style.flexGrow = 1;
                column.style.flexBasis = 0;
                _counters[entry.Type] = new Counter { Value = column.Q<Label>("value"), Detail = column.Q<Label>("detail") };
            }
            // every column (population + each resource) gets the same width
            resourceList.style.flexGrow = Mathf.Max(1, _counters.Count);

            // Goods in buildings change every tick, so the counters refresh once per tick.
            game.Ticks.Ticked += RefreshCounters;
            game.Population.Changed += RefreshPopulation;
            OnDispose(() => game.Ticks.Ticked -= RefreshCounters);
            OnDispose(() => game.Population.Changed -= RefreshPopulation);

            RefreshCounters();
            RefreshPopulation();
        }

        private void RefreshCounters()
        {
            foreach (var pair in _counters)
            {
                ResourceType type = pair.Key;
                Counter counter = pair.Value;
                float stockpile = _game.Resources.Get(type);
                float inBuildings = _game.Supply.TotalStored(type);

                counter.Value.text = $"{type.DisplayName}: {UIFormat.Whole(stockpile)}";
                counter.Value.EnableInClassList(NegativeClass, stockpile < 0f);

                string detail = "";
                bool negative = false;
                if (type == _game.Config.Money)
                {
                    float net = NetMoneyPerTick() * _game.Ticks.TicksPerSecond;
                    detail = $"{(net >= 0f ? "+" : "")}{net:0.00} / sec";
                    negative = net < 0f;
                }
                else
                {
                    // made minus what people eat (just "made" for things nobody eats, like Wood)
                    float net = (_game.Buildings.CurrentProductionPerTick(type) - _game.Population.DemandPerTick(type))
                                * _game.Ticks.TicksPerSecond;
                    detail = $"{(net >= 0f ? "+" : "")}{net:0.00} / sec";
                    negative = net < 0f;
                }
                if (inBuildings >= 1f)
                {
                    if (detail.Length > 0) detail += "   ";
                    detail += $"+{UIFormat.Whole(inBuildings)} in buildings";
                }
                counter.Detail.text = detail;
                counter.Detail.EnableInClassList(NegativeClass, negative);
            }
        }

        /// <summary>Taxes minus building upkeep, per tick.</summary>
        private float NetMoneyPerTick() =>
            _game.Population.IncomePerTick - _game.Buildings.UpkeepPerTick(_game.Config.Money);

        private void RefreshPopulation()
        {
            var population = _game.Population;
            _population.text = $"Housed: {population.Housed} / {population.Total}";

            _populationDetail.text = population.Starving > 0 ? $"Starving: {population.Starving}" : "";
            _populationDetail.EnableInClassList(NegativeClass, population.Starving > 0);
        }
    }
}
