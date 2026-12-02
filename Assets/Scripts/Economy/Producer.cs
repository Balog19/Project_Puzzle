using System;
using System.Collections.Generic;
using Puzzle.Core;
using UnityEngine;

namespace Puzzle.Economy
{
    /// <summary>
    /// Adds a building's production to that building's own <see cref="Inventory"/>. Two ways to produce:
    /// - Continuous (IntervalTicks = 0): the output is added every tick, times the land efficiency.
    /// - Timed (IntervalTicks > 0, e.g. a Farm making 1 Wheat every 10 ticks): the output is added in whole amounts
    ///   once per cycle; land efficiency and rule changes (Acid Storm, votes) make the cycle faster or slower.
    /// (Buildings that cut resources from the land, like a Lumberjack, use a Harvester instead.)
    /// Goods stay there until people within road reach take them (or storage collects them).
    /// Created by BuildingSystem for each placed building that produces; ticked in the Production phase.
    /// </summary>
    public class Producer : ITickable
    {
        /// <summary>The building's base output: per tick when continuous, per cycle when timed.</summary>
        public IReadOnlyList<ResourceAmount> OutputPerTick { get; }

        /// <summary>
        /// Land multiplier (1 = normal, 1.5 = 50% more / 50% faster). Live when an efficiency source is set
        /// (e.g. a Farmhouse, whose speed comes from its fields).
        /// </summary>
        public float Efficiency => _efficiencySource != null ? _efficiencySource() : _efficiency;

        /// <summary>True when the speed comes from outside (a Farmhouse's fields) rather than the land under it.</summary>
        public bool HasEfficiencySource => _efficiencySource != null;

        /// <summary>Output multiplier on the last tick: Efficiency (with fertility rule changes applied).</summary>
        public float LastMultiplier { get; private set; }

        /// <summary>Ticks per cycle at 100% speed, or 0 for continuous production.</summary>
        public int IntervalTicks { get; }

        public bool IsTimed => IntervalTicks > 0;

        /// <summary>How far along the current cycle is, 0-1 (timed only).</summary>
        public float Progress => IsTimed ? Mathf.Clamp01(_progress / IntervalTicks) : 0f;

        private readonly Inventory _target;
        private readonly bool _usesFertility;
        private float _progress;
        private readonly float _efficiency;
        private Func<float> _efficiencySource;

        /// <param name="intervalTicks">0 = add the output every tick; N = add it once every N ticks (at 100% speed).</param>
        public Producer(Inventory target, IReadOnlyList<ResourceAmount> outputPerTick, float efficiency = 1f,
            bool usesFertility = false, int intervalTicks = 0)
        {
            _target = target;
            OutputPerTick = outputPerTick;
            _efficiency = efficiency;
            LastMultiplier = efficiency;
            _usesFertility = usesFertility;
            IntervalTicks = Mathf.Max(0, intervalTicks);
        }

        /// <summary>
        /// Takes the speed from somewhere else every tick instead of the land under the building (a Farmhouse uses its
        /// fields). The source already includes fertility rule changes, so they aren't applied again here.
        /// </summary>
        public void SetEfficiencySource(Func<float> source)
        {
            _efficiencySource = source;
            LastMultiplier = CurrentMultiplier();
        }

        // land speed right now, with the fertility-influence rule change for fertility buildings using their own land
        private float CurrentMultiplier()
        {
            if (_efficiencySource != null) return Mathf.Max(0f, _efficiencySource());
            return _usesFertility
                ? Mathf.LerpUnclamped(1f, _efficiency, GameModifiers.FertilityInfluence())
                : _efficiency;
        }

        /// <summary>Average base output of one resource per tick at 100% speed (amount / interval when timed).</summary>
        public float AverageOutputPerTick(ResourceType type)
        {
            float total = 0f;
            foreach (ResourceAmount item in OutputPerTick)
            {
                if (item.Type == type) total += item.Amount;
            }
            return IsTimed ? total / IntervalTicks : total;
        }

        /// <summary>
        /// What it's making of one resource per tick right now: the average rate times land speed and rule changes
        /// (0 if land or a rule change stops it). Steady, unlike the whole amounts a timed producer adds.
        /// </summary>
        public float CurrentOutputPerTick(ResourceType type)
        {
            float multiplier = CurrentMultiplier();
            if (multiplier <= 0f || OutputPerTick.Count == 0) return 0f;
            ResourceType speedFrom = IsTimed ? OutputPerTick[0].Type : type;
            return AverageOutputPerTick(type) * multiplier * GameModifiers.Production(speedFrom, _usesFertility);
        }

        public void Tick()
        {
            LastMultiplier = CurrentMultiplier();
            if (LastMultiplier <= 0f) return;

            if (IsTimed)
            {
                TickTimed();
                return;
            }

            foreach (ResourceAmount item in OutputPerTick)
            {
                float multiplier = LastMultiplier * GameModifiers.Production(item.Type, _usesFertility);
                if (multiplier > 0f) _target.Add(item.Type, item.Amount * multiplier);
            }
        }

        // the cycle runs at land speed x rule changes for the main output; whole amounts are added each time it completes
        private void TickTimed()
        {
            if (OutputPerTick.Count == 0) return;

            _progress += LastMultiplier * GameModifiers.Production(OutputPerTick[0].Type, _usesFertility);
            while (_progress >= IntervalTicks)
            {
                _progress -= IntervalTicks;
                foreach (ResourceAmount item in OutputPerTick)
                {
                    _target.Add(item.Type, item.Amount);
                }
            }
        }
    }
}
