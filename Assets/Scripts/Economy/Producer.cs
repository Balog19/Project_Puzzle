using System;
using System.Collections.Generic;
using Puzzle.Core;
using UnityEngine;

namespace Puzzle.Economy
{
    /// <summary>
    /// Adds a building's production (times its land efficiency) to that building's own <see cref="Inventory"/> every tick.
    /// A producer can also need an input each tick (e.g. a Lumberjack harvesting nearby trees): then the output is
    /// scaled by how much of that input was found.
    /// Goods stay there until people within road reach take them (or, later, storage collects them).
    /// Created by BuildingSystem for each placed building that produces; ticked in the Production phase.
    /// </summary>
    public class Producer : ITickable
    {
        /// <summary>The building's base output per tick (before land efficiency).</summary>
        public IReadOnlyList<ResourceAmount> OutputPerTick { get; }

        /// <summary>Land multiplier applied to the output (1 = normal, 1.5 = 50% more).</summary>
        public float Efficiency { get; }

        /// <summary>Output multiplier on the last tick: Efficiency times the input fraction found (if any).</summary>
        public float LastMultiplier { get; private set; }

        private readonly Inventory _target;
        private readonly Func<float> _takeInput;
        private readonly bool _usesFertility;

        /// <param name="takeInput">
        /// Optional: called once per tick to gather this tick's input; returns the fraction found (0-1).
        /// </param>
        public Producer(Inventory target, IReadOnlyList<ResourceAmount> outputPerTick, float efficiency = 1f,
            Func<float> takeInput = null, bool usesFertility = false)
        {
            _target = target;
            OutputPerTick = outputPerTick;
            Efficiency = efficiency;
            _takeInput = takeInput;
            LastMultiplier = efficiency;
            _usesFertility = usesFertility;
        }

        public void Tick()
        {
            float input = _takeInput != null ? _takeInput() : 1f;
            float efficiency = _usesFertility
                ? Mathf.LerpUnclamped(1f, Efficiency, GameModifiers.FertilityInfluence())
                : Efficiency;
            LastMultiplier = efficiency * input;
            if (LastMultiplier <= 0f) return;

            foreach (ResourceAmount item in OutputPerTick)
            {
                float multiplier = LastMultiplier * GameModifiers.Production(item.Type, _usesFertility);
                if (multiplier > 0f) _target.Add(item.Type, item.Amount * multiplier);
            }
        }
    }
}
