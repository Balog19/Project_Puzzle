using System;
using Puzzle.Core;
using Puzzle.Economy;
using Puzzle.Population;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Puzzle.Loop
{
    public enum GameState
    {
        NotStarted,
        Playing,
        Won,
        Lost
    }

    //runs a level on top of Game: start, level clock, pause, win and lose
    // owns the survivalsystem and eventscheduler
    //put one "GameLoop" object in the scene next to Game and assign a LevelRules asset
    //steps once per game tick, after every Game system has ticked
    [DefaultExecutionOrder(-500)]
    public class GameLoop : MonoBehaviour
    {
        public static GameLoop Instance { get; private set; }

        [SerializeField] private LevelRules rules; // start as soon as play is pressed, off = show start screen first
        [SerializeField] private bool startOnPlay = true; // freeze game when won or lost
        [SerializeField] private bool freezeOnGameOver = true;
        [SerializeField] private string mainMenuScene = "MainMenu";

        public event Action<GameState> StateChanged;
        public event Action<bool> PausedChanged;
        //raised once per game tick while playing, after survival and events have run
        public event Action Ticked;

        public LevelRules Rules => rules;
        public GameState State { get; private set; } = GameState.NotStarted;
        public bool IsPlaying => State == GameState.Playing;
        public bool IsPaused { get; private set; }
        public float ElapsedSeconds { get; private set; }
        public float SecondsRemaining => rules != null ? Mathf.Max(0f, rules.SurviveSeconds - ElapsedSeconds) : 0f;
        public string EndReason { get; private set; }

        public SurvivalSystem Survival { get; private set; }
        public EventScheduler Events { get; private set; }
        public System.Random Random { get; private set; }

        private TickSystem _tickSystem;
        private int _ticks;
        private float _speedBeforePause = 1f;

        private void Awake()
        {
            Instance = this;
            Time.timeScale = 1f;
            GameModifiers.Clear();
        }

        private void Start()
        {
            Game game = Game.Instance;
            if (game == null || rules == null)
            {
                Debug.LogError("GameLoop needs a Game object in the scene and a Level Rules asset assigned.", this);
                enabled = false;
                return;
            }

            Random = new System.Random(rules.RandomSeed);
            Survival = new SurvivalSystem(this, game.Population, rules);
            Events = new EventScheduler(this, rules);
            Survival.PersonDied += OnPersonDied;

            _tickSystem = game.Ticks;
            _tickSystem.Ticked += OnTicked;

            if (startOnPlay)
            {
                StartGame();
            }
            else
            {
                Time.timeScale = 0f;   // nothing happens (no starving) until the player presses Start
                StateChanged?.Invoke(State);
            }
        }

        private void OnDestroy()
        {
            if (_tickSystem != null) _tickSystem.Ticked -= OnTicked;
            Survival?.Dispose();
            if (Instance == this) Instance = null;
        }

        public void StartGame()
        {
            if (State != GameState.NotStarted) return;
            _ticks = 0;
            ElapsedSeconds = 0f;
            Time.timeScale = 1f;
            SetState(GameState.Playing);
        }

        public void SetPaused(bool paused)
        {
            if (IsPaused == paused) return;
            IsPaused = paused;

            if (paused)
            {
                _speedBeforePause = Time.timeScale > 0f ? Time.timeScale : 1f;
                Time.timeScale = 0f;   // TickSystem follows scaled time so the whole game stops
            }
            else if (IsPlaying)
            {
                Time.timeScale = _speedBeforePause;
            }

            PausedChanged?.Invoke(paused);
        }

        //Reloads the scene, it must be in File > Build Profiles > Scene List
        public void Restart()
        {
            Time.timeScale = 1f;
            SceneManager.LoadScene(SceneManager.GetActiveScene().name);
        }
        public void GoToMainMenu()
        {
            Time.timeScale = 1f;
            SceneManager.LoadScene(mainMenuScene);
        }

        private void OnTicked()
        {
            if (!IsPlaying || IsPaused) return;

            _ticks++;
            ElapsedSeconds = _ticks * _tickSystem.TickDuration;

            Survival.Tick();
            if (!IsPlaying) return;

            Events.Tick();
            Ticked?.Invoke();
            if (!IsPlaying) return;

            if (ElapsedSeconds >= rules.SurviveSeconds)
                Win($"You kept your people alive for {FormatTime(rules.SurviveSeconds)}.");
        }

        private void OnPersonDied(Person person)
        {
            if (!IsPlaying) return;

            if (Survival.Deaths >= rules.MaxDeaths)
                Lose($"{Survival.Deaths} people died.");
            else if (rules.LoseIfEveryoneDies && Game.Instance.Population.Total == 0)
                Lose("Everyone is gone.");
        }

        public void Win(string reason)
        {
            if (!IsPlaying) return;
            EndReason = reason;
            SetState(GameState.Won);
        }

        public void Lose(string reason)
        {
            if (!IsPlaying) return;
            EndReason = reason;
            SetState(GameState.Lost);
        }

        private void SetState(GameState state)
        {
            State = state;
            if (freezeOnGameOver && (state == GameState.Won || state == GameState.Lost))
                Time.timeScale = 0f;
            StateChanged?.Invoke(state);
        }

        public static string FormatTime(float seconds)
        {
            int s = Mathf.Max(0, Mathf.CeilToInt(seconds));
            return $"{s / 60}:{s % 60:00}";
        }
    }
}