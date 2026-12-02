using System.Collections.Generic;
using Puzzle.Economy;
using UnityEngine;

namespace Puzzle.Loop
{
    [CreateAssetMenu(menuName = "Puzzle/Events/Rule Change", fileName = "RuleChange")]
    public class ModifierEvent : GameEvent
    {
        [SerializeField] private List<ModifierSpec> effects = new List<ModifierSpec>();
        [SerializeField, Min(0f)] private float duration = 60f;

        public override float Duration => duration;

        public override object Begin(GameLoop loop)
        {
            var tokens = new List<object>();
            foreach (ModifierSpec spec in effects)
            {
                if (spec != null) tokens.Add(GameModifiers.Add(spec));
            }
            return tokens;
        }

        public override void End(GameLoop loop, object state)
        {
            if (state is List<object> tokens)
                foreach (object token in tokens) GameModifiers.Remove(token);
        }
    }
}