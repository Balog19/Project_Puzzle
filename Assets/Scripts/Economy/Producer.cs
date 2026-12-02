using System;
using System.Collections.Generic;
using Puzzle.Core;
using UnityEngine;

namespace Puzzle.Economy
{
    /// <summary>
    /// Adds a building's production (times its land efficiency) to that building's own <see cref="Inventory"/> every tick.
    /// (Buildings that cut resources from the land, like a Lumberjack, use a Harvester instead.)
    /// Goods stay there until people within road reach take them (or, later, storage collects them).
    /// Created by BuildingSystem for each placed building that produces; ticked in the Production phase.
    /// </summary>
    public class Producer : ITickable
    {
        /// <summary>The building's base output per tick (before land efficiency).</summary>
        public IReadOnlyList<ResourceAmount> OutputPerTick { get; }

        /// <summary>Land multiplier applied to the output (1 = normal, 1.5 = 50% more).</summary>
        public float Efficiency { get; }

        /// <summary>Output multiplier on the last tick: Efficiency (with fertility rule changes applied).</summary>
        public float LastMultiplier { get; private set; }

        private readonly Inventory _target;
        private readonly bool _usesFertility;

        public Producer(Inventory target, IReadOnlyList<ResourceAmount> outputPerTick, float efficiency = 1f,
            bool usesFertility = false)
        {
            _target = target;
            OutputPerTick = outputPerTick;
            Efficiency = efficiency;
            LastMultiplier = efficiency;
            _usesFertility = usesFertility;
        }

        public void Tick()
        {
            float efficiency = _usesFertility
                ? Mathf.LerpUnclamped(1f, Efficiency, GameModifiers.FertilityInfluence())
                : Efficiency;
            LastMultiplier = efficiency;
            if (LastMultiplier <= 0f) return;

            foreach (ResourceAmount item in OutputPerTick)
            {
                float multiplier = LastMultiplier * GameModifiers.Production(item.Type, _usesFertility);
                if (multiplier > 0f) _target.Add(item.Type, item.Amount * multiplier);
            }
        }
    }
}
