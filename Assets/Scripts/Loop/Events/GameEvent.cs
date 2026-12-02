using UnityEngine;

namespace Puzzle.Loop
{
    //base for events
    public abstract class GameEvent : ScriptableObject
    {
        [SerializeField] private string title = "Event";
        [SerializeField, TextArea] private string description;
        [SerializeField] private bool announce = true;
        [SerializeField, Min(0f)] private float warningSeconds;
        [SerializeField] private bool redEventScreen;

        public string Title => title;
        public string Description => description;
        public bool Announce => announce;
        public float WarningSeconds => warningSeconds;
        public bool RedEventScreen => redEventScreen;

        public virtual float Duration => 0f;

        public abstract object Begin(GameLoop loop);

        public virtual void End(GameLoop loop, object state) { }
    }
}