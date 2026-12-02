using System;
using System.Collections.Generic;
using Puzzle.Economy;
using UnityEngine;

namespace Puzzle.Loop
{
    //runs the LevelRules timeline: warns before events, starts them on time, ends lasting ones, and handles votes
    public class EventScheduler
    {
        public class ActiveEffect
        {
            public string Title { get; internal set; }
            public float EndsAt { get; internal set; }
            internal Action End;
        }

        private class Pending
        {
            public GameEvent Event;
            public float At;
            public bool Warned;
        }

        public event Action<GameEvent, float> EventWarned;
        public event Action<GameEvent> EventStarted;
        public event Action<ActiveEffect> EffectEnded;
        public event Action<VoteEvent> VoteRequested;
        public event Action<VoteEvent, VoteEvent.Option> VoteResolved;

        public IReadOnlyList<ActiveEffect> ActiveEffects => _active;
        public VoteEvent CurrentVote { get; private set; }

        private readonly GameLoop _loop;
        private readonly List<Pending> _pending = new List<Pending>();
        private readonly List<ActiveEffect> _active = new List<ActiveEffect>();
        private readonly Queue<VoteEvent> _voteQueue = new Queue<VoteEvent>();

        public EventScheduler(GameLoop loop, LevelRules rules)
        {
            _loop = loop;

            foreach (LevelRules.ScheduledEvent s in rules.Schedule)
            {
                if (s == null || s.gameEvent == null) continue;
                int times = Mathf.Clamp(s.times, 1, 1000);
                for (int i = 0; i < times; i++)
                {
                    _pending.Add(new Pending { Event = s.gameEvent, At = s.atSeconds + i * s.repeatEvery });
                }
            }
            _pending.Sort((a, b) => a.At.CompareTo(b.At));
        }

        public void Tick()
        {
            float now = _loop.ElapsedSeconds;

            foreach (Pending p in _pending)
            {
                if (p.Warned || p.Event.WarningSeconds <= 0f) continue;
                if (now >= p.At - p.Event.WarningSeconds && now < p.At)
                {
                    p.Warned = true;
                    EventWarned?.Invoke(p.Event, p.At - now);
                }
            }

            while (_pending.Count > 0 && now >= _pending[0].At)
            {
                Pending p = _pending[0];
                _pending.RemoveAt(0);
                Run(p.Event);
                if (!_loop.IsPlaying || _loop.IsPaused) return;   // a vote paused the game
            }

            for (int i = _active.Count - 1; i >= 0; i--)
            {
                if (now < _active[i].EndsAt) continue;
                ActiveEffect effect = _active[i];
                _active.RemoveAt(i);
                effect.End?.Invoke();
                EffectEnded?.Invoke(effect);
            }
        }

        public void TriggerNow(GameEvent gameEvent)
        {
            if (gameEvent != null && _loop.IsPlaying) Run(gameEvent);
        }

        private void Run(GameEvent gameEvent)
        {
            object state;
            try
            {
                state = gameEvent.Begin(_loop);
            }
            catch (Exception e)
            {
                Debug.LogException(e, gameEvent);
                return;
            }

            EventStarted?.Invoke(gameEvent);

            if (gameEvent.Duration > 0f)
                AddEffect(gameEvent.Title, gameEvent.Duration, () => gameEvent.End(_loop, state));
        }

        private void AddEffect(string title, float duration, Action end)
        {
            _active.Add(new ActiveEffect { Title = title, EndsAt = _loop.ElapsedSeconds + duration, End = end });
        }

        public bool TryGetNext<T>(out T gameEvent, out float secondsUntil) where T : GameEvent
        {
            foreach (Pending p in _pending)
            {
                if (p.Event is T match)
                {
                    gameEvent = match;
                    secondsUntil = Mathf.Max(0f, p.At - _loop.ElapsedSeconds);
                    return true;
                }
            }
            gameEvent = null;
            secondsUntil = 0f;
            return false;
        }

        internal void StartVote(VoteEvent vote)
        {
            if (vote == null || vote.Options.Count == 0) return;

            if (CurrentVote != null)
            {
                _voteQueue.Enqueue(vote);
                return;
            }

            CurrentVote = vote;

            if (VoteRequested == null)
            {
                ResolveVote(0);
                return;
            }

            if (vote.PauseWhileVoting) _loop.SetPaused(true);
            VoteRequested.Invoke(vote);
        }

        public void ResolveVote(int optionIndex)
        {
            VoteEvent vote = CurrentVote;
            if (vote == null) return;
            CurrentVote = null;
            _loop.SetPaused(false);

            VoteEvent.Option option = vote.Options[Mathf.Clamp(optionIndex, 0, vote.Options.Count - 1)];

            var tokens = new List<object>();
            foreach (ModifierSpec spec in option.effects)
            {
                if (spec != null) tokens.Add(GameModifiers.Add(spec));
            }

            if (option.duration > 0f)
            {
                AddEffect(option.label, option.duration, () =>
                {
                    foreach (object token in tokens) GameModifiers.Remove(token);
                });
            }

            VoteResolved?.Invoke(vote, option);

            if (_voteQueue.Count > 0) StartVote(_voteQueue.Dequeue());
        }
    }
}