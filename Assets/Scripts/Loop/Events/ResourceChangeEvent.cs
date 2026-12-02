using System.Collections.Generic;
using Puzzle.Core;
using Puzzle.Economy;
using UnityEngine;

namespace Puzzle.Loop
{
    [CreateAssetMenu(menuName = "Puzzle/Events/Resource Change", fileName = "ResourceChange")]
    public class ResourceChangeEvent : GameEvent
    {
        [SerializeField] private List<ResourceAmount> give = new List<ResourceAmount>();
        [SerializeField] private List<ResourceAmount> take = new List<ResourceAmount>();

        public override object Begin(GameLoop loop)
        {
            ResourceSystem resources = Game.Instance.Resources;
            foreach (ResourceAmount r in give) resources.Add(r.Type, r.Amount);
            foreach (ResourceAmount r in take) resources.Take(r.Type, r.Amount);
            return null;
        }
    }
}