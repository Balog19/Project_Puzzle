using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;
using Puzzle.Menu;

namespace Puzzle.Loop
{

    [RequireComponent(typeof(UIDocument))]
    public class PauseMenu : MonoBehaviour
    {
        [SerializeField] private GameLoop loop;
        [Tooltip("Key that opens and closes the menu. None = only the on-screen button.\n" +
                 "Escape may clash with cancelling building placement.")]
        [SerializeField] private Key pauseKey = Key.P;
        [SerializeField] private bool showPauseButton = true;

        private static readonly Color Panel = new Color(0.08f, 0.09f, 0.11f, 0.92f);
        private static readonly Color ButtonColor = new Color(0.16f, 0.18f, 0.24f, 1f);
        private static readonly Color ButtonHover = new Color(0.25f, 0.28f, 0.38f, 1f);

        private VisualElement _menu;
        private Button _pauseButton;
        private bool _open;
        private VisualElement _mainPage;
        private VisualElement _settingsPage;

        public bool IsOpen => _open;

        private void OnEnable() => Build();

        private void Start()
        {
            if (loop == null) loop = GameLoop.Instance;
        }

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && pauseKey != Key.None && keyboard[pauseKey].wasPressedThisFrame) Toggle();

            bool canPause = loop != null && loop.IsPlaying;
            if (_pauseButton != null)
                _pauseButton.style.display = showPauseButton && canPause && !_open ? DisplayStyle.Flex : DisplayStyle.None;
            if (_open && !canPause) Close();
        }

        public void Toggle()
        {
            if (_open) Close();
            else Open();
        }

        public void Open()
        {
            if (_open || loop == null || !loop.IsPlaying) return;
            _open = true;
            _menu.style.display = DisplayStyle.Flex;
            loop.SetPaused(true);
        }

        public void Close()
        {
            if (!_open) return;
            _open = false;
            _menu.style.display = DisplayStyle.None;
            ShowSettings(false);
            if (loop != null && loop.IsPlaying && (loop.Events == null || loop.Events.CurrentVote == null))
                loop.SetPaused(false);
        }

        private void ShowSettings(bool show)
        {
            _mainPage.style.display = show ? DisplayStyle.None : DisplayStyle.Flex;
            _settingsPage.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        private void Build()
        {
            VisualElement root = GetComponent<UIDocument>().rootVisualElement;
            root.Clear();
            root.pickingMode = PickingMode.Ignore;

            _pauseButton = new Button(Open) { text = "II" };
            _pauseButton.style.position = Position.Absolute;
            _pauseButton.style.top = 14;
            _pauseButton.style.right = 14;
            _pauseButton.style.width = _pauseButton.style.height = 44;
            _pauseButton.style.fontSize = 18;
            _pauseButton.style.unityFontStyleAndWeight = FontStyle.Bold;
            Style(_pauseButton);
            root.Add(_pauseButton);

            _menu = new VisualElement();
            _menu.style.position = Position.Absolute;
            _menu.style.left = _menu.style.right = _menu.style.top = _menu.style.bottom = 0;
            _menu.style.backgroundColor = new Color(0f, 0f, 0f, 0.55f);
            _menu.style.justifyContent = Justify.Center;
            _menu.style.alignItems = Align.Center;
            _menu.style.display = DisplayStyle.None;

            var box = new VisualElement();
            box.style.backgroundColor = Panel;
            box.style.paddingLeft = box.style.paddingRight = box.style.paddingTop = box.style.paddingBottom = 24;
            box.style.alignItems = Align.Center;
            Round(box, 10);

            _mainPage = new VisualElement();
            _mainPage.style.alignItems = Align.Center;

            var title = new Label("Paused") { pickingMode = PickingMode.Ignore };
            title.style.fontSize = 34;
            title.style.color = Color.white;
            title.style.unityFontStyleAndWeight = FontStyle.Bold;
            title.style.marginBottom = 12;
            _mainPage.Add(title);

            _mainPage.Add(MenuButton("Resume", Close));
            _mainPage.Add(MenuButton("Settings", () => ShowSettings(true)));
            _mainPage.Add(MenuButton("Restart", () => loop.Restart()));
            _mainPage.Add(MenuButton("Main Menu", () => loop.GoToMainMenu()));
            _mainPage.Add(MenuButton("Quit", Quit));
            box.Add(_mainPage);

            _settingsPage = SettingsPanel.Create(() => ShowSettings(false), MenuButton);
            _settingsPage.style.display = DisplayStyle.None;
            box.Add(_settingsPage);

            _menu.Add(box);
            root.Add(_menu);
        }

        private static Button MenuButton(string text, System.Action onClick)
        {
            var button = new Button(onClick) { text = text };
            button.style.width = 240;
            button.style.height = 46;
            button.style.marginTop = button.style.marginBottom = 5;
            button.style.fontSize = 19;
            Style(button);
            return button;
        }

        private static void Style(Button button)
        {
            button.style.color = Color.white;
            button.style.backgroundColor = ButtonColor;
            button.style.borderLeftWidth = button.style.borderRightWidth =
                button.style.borderTopWidth = button.style.borderBottomWidth = 0;
            Round(button, 8);
            button.RegisterCallback<PointerEnterEvent>(_ => button.style.backgroundColor = ButtonHover);
            button.RegisterCallback<PointerLeaveEvent>(_ => button.style.backgroundColor = ButtonColor);
        }

        private static void Round(VisualElement e, float radius)
        {
            e.style.borderTopLeftRadius = e.style.borderTopRightRadius =
                e.style.borderBottomLeftRadius = e.style.borderBottomRightRadius = radius;
        }
    }
}