using Puzzle.Core;
using Puzzle.Population;
using UnityEngine;

namespace Puzzle.Loop
{
    [CreateAssetMenu(menuName = "Puzzle/Events/Refugees Arrive", fileName = "Refugees")]
    public class RefugeeArrivalEvent : GameEvent
    {
        [SerializeField, Min(1)] private int people = 3;

        public int People => people;

        public override object Begin(GameLoop loop)
        {
            PopulationSystem population = Game.Instance.Population;
            for (int i = 0; i < people; i++)
            {
                population.AddPerson();
            }
            population.HouseHomeless();
            return null;
        }
    }
}