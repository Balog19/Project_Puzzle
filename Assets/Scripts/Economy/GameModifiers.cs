using System;
using System.Collections.Generic;
using UnityEngine;

namespace Puzzle.Economy
{
    public enum ModifierKind
    {
        Production,
        Consumption,
        FertilityInfluence
    }

    //set up in an event or vote option in the Inspector
    [Serializable]
    public class ModifierSpec
    {
        public ModifierKind kind = ModifierKind.Production; // only this resource, empty = every resource
        public ResourceType resource; // production only, affects only buildings that use fertility
        public bool onlyFertilityBuildings; // 1 = no change, 0.5 = half, 2 = double, 0 = none
// fertility influence: 0 = land quality doesnt matter, 1 = normal
        [Min(0f)] public float multiplier = 0.5f;

        public ModifierSpec Copy() => (ModifierSpec)MemberwiseClone();
    }

    //global rule changes that are active rn. the producer and person ask for the combined
    // multiplier every tick and events add modifiersand remove them when they end
    public static class GameModifiers
    {
        private static readonly List<ModifierSpec> Active = new List<ModifierSpec>();

        public static event Action Changed;

        //adds a modifier. keep the returned token to remove a later
        public static object Add(ModifierSpec spec)
        {
            if (spec == null) return null;
            ModifierSpec copy = spec.Copy();   //unique token and safe from edits to the asset
            Active.Add(copy);
            Changed?.Invoke();
            return copy;
        }

        public static void Remove(object token)
        {
            if (token is ModifierSpec spec && Active.Remove(spec)) Changed?.Invoke();
        }

        public static void Clear()
        {
            Active.Clear();
            Changed?.Invoke();
        }

        //output multiplier for a building producing this resource
        public static float Production(ResourceType resource, bool buildingUsesFertility)
        {
            float m = 1f;
            foreach (ModifierSpec s in Active)
            {
                if (s.kind != ModifierKind.Production) continue;
                if (s.resource != null && s.resource != resource) continue;
                if (s.onlyFertilityBuildings && !buildingUsesFertility) continue;
                m *= s.multiplier;
            }
            return m;
        }

        //how much people use of this resource for their needs, as a multiplier
        public static float Consumption(ResourceType resource)
        {
            float m = 1f;
            foreach (ModifierSpec s in Active)
            {
                if (s.kind != ModifierKind.Consumption) continue;
                if (s.resource != null && s.resource != resource) continue;
                m *= s.multiplier;
            }
            return m;
        }

        //0 = land quality ignored (every farm at 100%), 1 = normal
        public static float FertilityInfluence()
        {
            float m = 1f;
            foreach (ModifierSpec s in Active)
            {
                if (s.kind == ModifierKind.FertilityInfluence) m *= s.multiplier;
            }
            return m;
        }
    }
}