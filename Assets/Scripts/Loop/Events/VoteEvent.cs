using System;
using System.Collections.Generic;
using Puzzle.Economy;
using UnityEngine;

namespace Puzzle.Loop
{
    [CreateAssetMenu(menuName = "Puzzle/Events/Vote", fileName = "Vote")]
    public class VoteEvent : GameEvent
    {
        [Serializable]
        public class Option
        {
            public string label = "Yes";
            [TextArea] public string description;
            public List<ModifierSpec> effects = new List<ModifierSpec>();
            [Min(0f)] public float duration;
        }

        [SerializeField] private List<Option> options = new List<Option>();
        [SerializeField] private bool pauseWhileVoting = true;

        public IReadOnlyList<Option> Options => options;
        public bool PauseWhileVoting => pauseWhileVoting;

        public override object Begin(GameLoop loop)
        {
            loop.Events.StartVote(this);
            return null;
        }
    }
}