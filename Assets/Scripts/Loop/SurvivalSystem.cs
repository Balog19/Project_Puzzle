using System;
using System.Collections.Generic;
using Puzzle.Population;
using UnityEngine;

namespace Puzzle.Loop
{
    //people die when needs are left unmet for too long. uses each Person's NeedState so it only decides how long is too long, it never changes how people eat
    public class SurvivalSystem : IDisposable
    {
        public event Action<Person> PersonDied;

        public int Deaths { get; private set; }

        public int AtRisk { get; private set; }

        public float SecondsUntilNextDeath { get; private set; } = -1f;

        private readonly GameLoop _loop;
        private readonly PopulationSystem _population;
        private readonly LevelRules _rules;
        private readonly Dictionary<Person, int> _unmetTicks = new Dictionary<Person, int>();
        private readonly Dictionary<Person, int> _deadline = new Dictionary<Person, int>();
        private readonly List<Person> _dying = new List<Person>();

        public SurvivalSystem(GameLoop loop, PopulationSystem population, LevelRules rules)
        {
            _loop = loop;
            _population = population;
            _rules = rules;
            _population.PersonRemoved += Forget;
        }

        public void Dispose()
        {
            if (_population != null) _population.PersonRemoved -= Forget;
        }

        public void Tick()
        {
            if (_loop.ElapsedSeconds < _rules.StartingGraceSeconds)
            {
                AtRisk = 0;
                SecondsUntilNextDeath = -1f;
                _unmetTicks.Clear();
                _deadline.Clear();
                return;
            }
            int ticksPerSecond = Core.Game.Instance.Ticks.TicksPerSecond;
            int soonest = int.MaxValue;
            AtRisk = 0;
            _dying.Clear();

            foreach (Person person in _population.People)
            {
                if (!IsInDanger(person))
                {
                    Forget(person);
                    continue;
                }

                if (!_deadline.TryGetValue(person, out int deadline))
                {
                    float seconds = _rules.GraceSeconds + (float)_loop.Random.NextDouble() * _rules.ExtraRandomSeconds;
                    deadline = Mathf.Max(1, Mathf.RoundToInt(seconds * ticksPerSecond));
                    _deadline[person] = deadline;
                }

                _unmetTicks.TryGetValue(person, out int unmet);
                unmet++;
                _unmetTicks[person] = unmet;

                AtRisk++;
                soonest = Mathf.Min(soonest, deadline - unmet);
                if (unmet >= deadline) _dying.Add(person);
            }

            SecondsUntilNextDeath = soonest == int.MaxValue ? -1f : Mathf.Max(0, soonest) / (float)ticksPerSecond;

            foreach (Person person in _dying)
            {
                Kill(person);
                if (!_loop.IsPlaying) break;
            }
        }

        public void Kill(Person person)
        {
            if (!_population.RemovePerson(person)) return;
            Deaths++;
            PersonDied?.Invoke(person);
        }

        public float SecondsLeft(Person person)
        {
            if (!_deadline.TryGetValue(person, out int deadline)) return -1f;
            _unmetTicks.TryGetValue(person, out int unmet);
            return Mathf.Max(0, deadline - unmet) / (float)Core.Game.Instance.Ticks.TicksPerSecond;
        }

        private bool IsInDanger(Person person)
        {
            if (!person.IsHoused && !_rules.HomelessCanDie) return false;

            foreach (NeedState need in person.Needs)
            {
                if (!need.IsMet && IsDeadly(need.Type)) return true;
            }
            return false;
        }

        private bool IsDeadly(NeedType type)
        {
            if (_rules.DeadlyNeeds.Count == 0) return true;
            foreach (NeedType deadly in _rules.DeadlyNeeds)
            {
                if (deadly == type) return true;
            }
            return false;
        }

        private void Forget(Person person)
        {
            _unmetTicks.Remove(person);
            _deadline.Remove(person);
        }
    }
}