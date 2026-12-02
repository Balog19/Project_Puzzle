using System;
using System.Collections.Generic;
using Puzzle.Population;
using UnityEngine;

namespace Puzzle.Loop
{
    //level rules like how long to survive, how many deaths lose it,
    //how fast people die, and the timeline of events
    //times are in seconds of game time
    [CreateAssetMenu(menuName = "Puzzle/Level Rules", fileName = "LevelRules")]
    public class LevelRules : ScriptableObject
    {
        [Serializable]
        public class ScheduledEvent
        {
            public GameEvent gameEvent;
            [Min(0f)] public float atSeconds = 30f;
            [Min(1)] public int times = 1;
            [Min(1f)] public float repeatEvery = 60f;
        }

        [Header("Win")]
        [SerializeField, Min(1f)] private float surviveSeconds = 300f; //how long u need to survive to win

        [Header("Lose")]
        [SerializeField, Min(1)] private int maxDeaths = 5; //how many ppl have died for game to lose
        [SerializeField] private bool loseIfEveryoneDies = true;

        [Header("Dying")]
        [SerializeField, Min(0f)] private float startingGraceSeconds = 60f;
        [SerializeField] private List<NeedType> deadlyNeeds = new List<NeedType>();
        [SerializeField, Min(0f)] private float graceSeconds = 20f;
        [SerializeField, Min(0f)] private float extraRandomSeconds = 10f;
        [SerializeField] private bool homelessCanDie = true;

        [Header("Events")]
        [SerializeField] private List<ScheduledEvent> schedule = new List<ScheduledEvent>();
        [SerializeField] private int randomSeed = 1;

        public float SurviveSeconds => surviveSeconds;
        public int MaxDeaths => maxDeaths;
        public bool LoseIfEveryoneDies => loseIfEveryoneDies;
        public IReadOnlyList<NeedType> DeadlyNeeds => deadlyNeeds;
        public float GraceSeconds => graceSeconds;
        public float ExtraRandomSeconds => extraRandomSeconds;
        public bool HomelessCanDie => homelessCanDie;
        public IReadOnlyList<ScheduledEvent> Schedule => schedule;
        public int RandomSeed => randomSeed;
        public float StartingGraceSeconds => startingGraceSeconds;
    }
}