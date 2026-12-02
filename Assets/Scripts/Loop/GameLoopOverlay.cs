using System;
using System.Text;
using Puzzle.Core;
using Puzzle.Population;
using UnityEngine;
using UnityEngine.UIElements;

namespace Puzzle.Loop
{
    //status box (time left, deaths, whos starving, next arrival, active events),
    //banner for warnings and events
    //centred popup for start, win, lose and votes
    [RequireComponent(typeof(UIDocument))]
    public class GameLoopOverlay : MonoBehaviour
    {
        [SerializeField] private GameLoop loop;
        [SerializeField] private bool showStatus = true;
        [SerializeField] private Vector2 statusPosition = new Vector2(16f, 90f);
        [SerializeField, Min(0.5f)] private float bannerSeconds = 4f;
        [Header("Red event screen")]
        [SerializeField, Min(0.5f)] private float alertSeconds = 3.5f;
        [SerializeField, Range(0f, 1f)] private float alertMaxTint = 0.35f;
        [SerializeField, Min(0.1f)] private float alertFlashSpeed = 2f;

        private static readonly Color Panel = new Color(0.08f, 0.09f, 0.11f, 0.85f);
        private static readonly Color Warning = new Color(1f, 0.6f, 0.25f);

        private Label _status;
        private VisualElement _banner;
        private Label _bannerTitle;
        private Label _bannerBody;
        private VisualElement _modal;
        private Label _modalTitle;
        private Label _modalBody;
        private VisualElement _modalButtons;
        private VisualElement _alert;
        private Label _alertTitle;
        private Label _alertBody;
        private float _alertEndsAt = -1f;

        private float _bannerHideAt;
        private float _refreshTimer;
        private bool _subscribed;
        private readonly StringBuilder _sb = new StringBuilder();

        private void OnEnable()
        {
            Build();
            if (loop != null && loop.Events != null) Subscribe();
        }

        private void OnDisable()
        {
            Unsubscribe();
        }

        private void Start()
        {
            if (loop == null) loop = GameLoop.Instance;
            if (loop == null || loop.Events == null) return;
            Subscribe();
            ShowState(loop.State);
        }

        private void Update()
        {
            if (_alertEndsAt > 0f) UpdateAlert();
            if (_banner != null && _banner.style.display == DisplayStyle.Flex && Time.unscaledTime >= _bannerHideAt)
                _banner.style.display = DisplayStyle.None;

            _refreshTimer -= Time.unscaledDeltaTime;
            if (_refreshTimer > 0f) return;
            _refreshTimer = 0.25f;
            RefreshStatus();
        }

        private void Subscribe()
        {
            if (_subscribed) return;
            _subscribed = true;
            loop.StateChanged += ShowState;
            loop.Events.EventWarned += OnWarned;
            loop.Events.EventStarted += OnStarted;
            loop.Events.EffectEnded += OnEffectEnded;
            loop.Events.VoteRequested += OnVoteRequested;
            loop.Events.VoteResolved += OnVoteResolved;
        }

        private void Unsubscribe()
        {
            if (!_subscribed || loop == null) return;
            _subscribed = false;
            loop.StateChanged -= ShowState;
            if (loop.Events == null) return;
            loop.Events.EventWarned -= OnWarned;
            loop.Events.EventStarted -= OnStarted;
            loop.Events.EffectEnded -= OnEffectEnded;
            loop.Events.VoteRequested -= OnVoteRequested;
            loop.Events.VoteResolved -= OnVoteResolved;
        }

        private void OnWarned(GameEvent e, float secondsUntil)
        {
            string title = $"{e.Title.ToUpperInvariant()} INCOMING";
            string body = $"In {Mathf.CeilToInt(secondsUntil)} seconds. {e.Description}";
            if (e.RedEventScreen) ShowAlert(title, body);
            else ShowBanner(title, body, Warning);
        }

        private void OnStarted(GameEvent e)
        {
            if (!e.Announce || e is VoteEvent) return;   // votes get the popup instead
            if (e.RedEventScreen) ShowAlert(e.Title.ToUpperInvariant(), e.Description);
            else ShowBanner(e.Title, e.Description, Color.white);
        }

        private void OnEffectEnded(EventScheduler.ActiveEffect effect) =>
            ShowBanner($"{effect.Title} has ended", "", Color.white);

        private void OnVoteResolved(VoteEvent vote, VoteEvent.Option option)
        {
            HideModal();
            ShowBanner($"The town chose: {option.label}", option.description, Color.white);
        }

        private void OnVoteRequested(VoteEvent vote)
        {
            ShowModal(vote.Title, vote.Description);
            for (int i = 0; i < vote.Options.Count; i++)
            {
                VoteEvent.Option option = vote.Options[i];
                int index = i;
                string text = string.IsNullOrEmpty(option.description)
                    ? option.label
                    : $"<b>{option.label}</b>\n<size=85%>{option.description}</size>";
                AddModalButton(text, () => loop.Events.ResolveVote(index));
            }
        }

        private void ShowState(GameState state)
        {
            LevelRules rules = loop.Rules;
            switch (state)
            {
                case GameState.NotStarted:
                    ShowModal("Ready?",
                        $"Keep your people alive for {GameLoop.FormatTime(rules.SurviveSeconds)}.\n" +
                        $"If {rules.MaxDeaths} people die, the colony is lost.");
                    AddModalButton("Start", loop.StartGame);
                    break;

                case GameState.Won:
                    ShowModal("You survived!", $"{loop.EndReason}\n{loop.Survival.Deaths} died along the way.");
                    AddModalButton("Play again", loop.Restart);
                    AddModalButton("Main Menu", loop.GoToMainMenu);
                    break;

                case GameState.Lost:
                    ShowModal("The colony was lost",
                        $"{loop.EndReason}\nYou lasted {GameLoop.FormatTime(loop.ElapsedSeconds)}.");
                    AddModalButton("Try again", loop.Restart);
                    AddModalButton("Main Menu", loop.GoToMainMenu);
                    break;

                default:
                    if (loop.Events.CurrentVote == null) HideModal();
                    break;
            }
        }

        private void RefreshStatus()
        {
            if (_status == null) return;
            bool visible = showStatus && loop != null && loop.Survival != null && Game.Instance != null;
            _status.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (!visible) return;

            PopulationSystem population = Game.Instance.Population;
            SurvivalSystem survival = loop.Survival;
            _sb.Clear();

            _sb.Append("Survive  <b>").Append(GameLoop.FormatTime(loop.SecondsRemaining)).Append("</b>\n");
            float settling = loop.Rules.StartingGraceSeconds - loop.ElapsedSeconds;
            if (settling > 0f)
                _sb.Append("<color=#7CD67C>Settling in, no starving for ")
                   .Append(GameLoop.FormatTime(settling)).Append("</color>\n");
            _sb.Append("Deaths  ").Append(survival.Deaths).Append(" / ").Append(loop.Rules.MaxDeaths).Append('\n');
            _sb.Append("People  ").Append(population.Total);
            if (population.Homeless > 0) _sb.Append("  (").Append(population.Homeless).Append(" homeless)");
            _sb.Append('\n');

            if (survival.AtRisk > 0)
                _sb.Append("<color=#FF6B5B>").Append(survival.AtRisk).Append(" starving, next death in ")
                   .Append(GameLoop.FormatTime(survival.SecondsUntilNextDeath)).Append("</color>\n");

            if (loop.Events.TryGetNext(out RefugeeArrivalEvent next, out float seconds))
                _sb.Append("Next arrival  ").Append(next.People).Append(" people in ")
                   .Append(GameLoop.FormatTime(seconds)).Append('\n');

            foreach (EventScheduler.ActiveEffect effect in loop.Events.ActiveEffects)
                _sb.Append("<color=#F2C14E>").Append(effect.Title).Append("</color>  ")
                   .Append(GameLoop.FormatTime(effect.EndsAt - loop.ElapsedSeconds)).Append(" left\n");

            _status.text = _sb.ToString().TrimEnd('\n');
        }
                private void ShowAlert(string title, string body)
        {
            _alertTitle.text = title;
            _alertBody.text = body;
            _alertBody.style.display = string.IsNullOrEmpty(body) ? DisplayStyle.None : DisplayStyle.Flex;
            _alert.style.display = DisplayStyle.Flex;
            _alertEndsAt = Time.unscaledTime + alertSeconds;
        }

        private void UpdateAlert()
        {
            float remaining = _alertEndsAt - Time.unscaledTime;
            if (remaining <= 0f)
            {
                _alert.style.display = DisplayStyle.None;
                _alertEndsAt = -1f;
                return;
            }

            float pulse = 0.6f + 0.4f * Mathf.Sin(Time.unscaledTime * alertFlashSpeed * Mathf.PI * 2f);            float fade = Mathf.Clamp01(remaining / 0.5f);   // fades out over the last half second
            _alert.style.backgroundColor = new Color(0.85f, 0.05f, 0.05f, alertMaxTint * pulse * fade);
            _alertTitle.style.opacity = fade;
            _alertBody.style.opacity = fade;
        }
        private void ShowBanner(string title, string body, Color color)
        {
            _bannerTitle.text = title;
            _bannerTitle.style.color = color;
            _bannerBody.text = body;
            _bannerBody.style.display = string.IsNullOrEmpty(body) ? DisplayStyle.None : DisplayStyle.Flex;
            _banner.style.display = DisplayStyle.Flex;
            _bannerHideAt = Time.unscaledTime + bannerSeconds;
        }

        private void ShowModal(string title, string body)
        {
            _modalTitle.text = title;
            _modalBody.text = body;
            _modalBody.style.display = string.IsNullOrEmpty(body) ? DisplayStyle.None : DisplayStyle.Flex;
            _modalButtons.Clear();
            _modal.style.display = DisplayStyle.Flex;
        }

        private void HideModal() => _modal.style.display = DisplayStyle.None;

        private void AddModalButton(string text, Action onClick)
        {
            var button = new Button(onClick) { text = text };
            button.style.marginTop = 8;
            button.style.paddingTop = button.style.paddingBottom = 8;
            button.style.fontSize = 16;
            button.style.whiteSpace = WhiteSpace.Normal;
            _modalButtons.Add(button);
        }

        private void Build()
        {
            VisualElement root = GetComponent<UIDocument>().rootVisualElement;
            root.Clear();
            root.pickingMode = PickingMode.Ignore;   // clicks go through to the game except on the popup

            _status = new Label { pickingMode = PickingMode.Ignore };
            _status.style.position = Position.Absolute;
            _status.style.left = statusPosition.x;
            _status.style.top = statusPosition.y;
            _status.style.fontSize = 15;
            _status.style.color = Color.white;
            _status.style.whiteSpace = WhiteSpace.Normal;
            Box(_status, 10);
            root.Add(_status);

            _banner = new VisualElement { pickingMode = PickingMode.Ignore };
            _banner.style.position = Position.Absolute;
            _banner.style.top = 24;
            _banner.style.left = 0;
            _banner.style.right = 0;
            _banner.style.alignItems = Align.Center;
            _banner.style.display = DisplayStyle.None;
            var bannerBox = new VisualElement { pickingMode = PickingMode.Ignore };
            bannerBox.style.maxWidth = 640;
            bannerBox.style.alignItems = Align.Center;
            Box(bannerBox, 14);
            _bannerTitle = Text(26, true);
            _bannerBody = Text(16, false);
            _bannerBody.style.unityTextAlign = TextAnchor.MiddleCenter;
            bannerBox.Add(_bannerTitle);
            bannerBox.Add(_bannerBody);
            _banner.Add(bannerBox);
            root.Add(_banner);

            _alert = new VisualElement { pickingMode = PickingMode.Ignore };
            _alert.style.position = Position.Absolute;
            _alert.style.left = _alert.style.right = _alert.style.top = _alert.style.bottom = 0;
            _alert.style.justifyContent = Justify.Center;
            _alert.style.alignItems = Align.Center;
            _alert.style.display = DisplayStyle.None;
            _alertTitle = Text(64, true);
            _alertTitle.style.unityTextAlign = TextAnchor.MiddleCenter;
            _alertTitle.style.unityTextOutlineWidth = 1f;
            _alertTitle.style.unityTextOutlineColor = Color.black;
            _alertBody = Text(24, false);
            _alertBody.style.unityTextAlign = TextAnchor.MiddleCenter;
            _alertBody.style.marginTop = 8;
            _alertBody.style.maxWidth = 900;
            _alert.Add(_alertTitle);
            _alert.Add(_alertBody);
            root.Add(_alert);

            _modal = new VisualElement();   // full-screen, blocks clicks while open
            _modal.style.position = Position.Absolute;
            _modal.style.left = _modal.style.right = _modal.style.top = _modal.style.bottom = 0;
            _modal.style.backgroundColor = new Color(0f, 0f, 0f, 0.55f);
            _modal.style.justifyContent = Justify.Center;
            _modal.style.alignItems = Align.Center;
            _modal.style.display = DisplayStyle.None;
            var modalBox = new VisualElement();
            modalBox.style.minWidth = 360;
            modalBox.style.maxWidth = 520;
            Box(modalBox, 22);
            _modalTitle = Text(28, true);
            _modalBody = Text(16, false);
            _modalBody.style.marginTop = 6;
            _modalButtons = new VisualElement();
            _modalButtons.style.marginTop = 10;
            modalBox.Add(_modalTitle);
            modalBox.Add(_modalBody);
            modalBox.Add(_modalButtons);
            _modal.Add(modalBox);
            root.Add(_modal);
        }

        private static Label Text(int size, bool bold)
        {
            var label = new Label { pickingMode = PickingMode.Ignore };
            label.style.fontSize = size;
            label.style.color = Color.white;
            label.style.whiteSpace = WhiteSpace.Normal;
            if (bold) label.style.unityFontStyleAndWeight = FontStyle.Bold;
            return label;
        }

        private static void Box(VisualElement e, float padding)
        {
            e.style.backgroundColor = Panel;
            e.style.paddingLeft = e.style.paddingRight = e.style.paddingTop = e.style.paddingBottom = padding;
            e.style.borderTopLeftRadius = e.style.borderTopRightRadius =
                e.style.borderBottomLeftRadius = e.style.borderBottomRightRadius = 8;
        }
    }
}