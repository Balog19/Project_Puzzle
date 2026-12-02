using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace Puzzle.Menu
{
    [RequireComponent(typeof(UIDocument))]
    public class MainMenu : MonoBehaviour
    {
        [Header("Text")]
        [SerializeField] private string title = "Planetary Management Co.";
        [SerializeField, TextArea] private string subtitle =
            "Solar flares are tearing the system apart. Help each planet survive.";
        [SerializeField, TextArea(6, 14)] private string howToPlay =
            "Refugees arrive over time. They need homes and food, or they won't survive.\n\n" +
            "• Build houses to shelter them.\n" +
            "• Build farms and connect them to houses with roads, so people can reach the food.\n" +
            "• Only people in homes are able to reach the food.\n" +
            "• Watch for disasters: meteor showers, acid storms and more.\n" +
            "• The town will sometimes vote on new rules. Choose carefully.\n\n" +
            "Survive until the timer runs out. If too many people die, the colony is lost.";

        [Header("Scenes")]
        [SerializeField] private string gameScene = "HannahTestScene";

        [Header("Look")]
        [SerializeField] private Color background = new Color(0.04f, 0.05f, 0.10f);
        [SerializeField] private Color accent = new Color(1f, 0.6f, 0.25f);
        [SerializeField] private Texture2D backgroundImage;
        [SerializeField, Range(0, 400)] private int stars = 140;

        private static readonly Color ButtonColor = new Color(0.13f, 0.15f, 0.23f, 0.95f);
        private static readonly Color ButtonHover = new Color(0.22f, 0.25f, 0.38f, 1f);

        private VisualElement _mainPage;
        private VisualElement _howToPage;
        private VisualElement _settingsPage;

        private void OnEnable()
        {
            Time.timeScale = 1f; 
            Build();
        }

        public void Play() => SceneManager.LoadScene(gameScene);

        public void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        private void ShowHowTo(bool show)
        {
            _mainPage.style.display = show ? DisplayStyle.None : DisplayStyle.Flex;
            _howToPage.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private void ShowSettings(bool show)
        {
            _mainPage.style.display = show ? DisplayStyle.None : DisplayStyle.Flex;
            _settingsPage.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private void Build()
        {
            VisualElement root = GetComponent<UIDocument>().rootVisualElement;
            root.Clear();

            VisualElement screen = Fill();
            screen.style.backgroundColor = background;
            if (backgroundImage != null) screen.style.backgroundImage = backgroundImage;
            root.Add(screen);
            AddStars(screen);

            _mainPage = Page();
            Label titleLabel = Text(title, 72, true);
            titleLabel.style.color = accent;
            _mainPage.Add(titleLabel);
            Label subtitleLabel = Text(subtitle, 20, false);
            subtitleLabel.style.maxWidth = 640;
            subtitleLabel.style.marginBottom = 44;
            subtitleLabel.style.opacity = 0.85f;
            _mainPage.Add(subtitleLabel);
            _mainPage.Add(MenuButton("Play", Play));
            _mainPage.Add(MenuButton("How to Play", () => ShowHowTo(true)));
            _mainPage.Add(MenuButton("Settings", () => ShowSettings(true)));
            _mainPage.Add(MenuButton("Quit", Quit));
            screen.Add(_mainPage);

            _howToPage = Page();
            _howToPage.style.display = DisplayStyle.None;
            Label howTitle = Text("How to Play", 44, true);
            howTitle.style.color = accent;
            howTitle.style.marginBottom = 16;
            _howToPage.Add(howTitle);
            Label body = Text(howToPlay, 18, false);
            body.style.maxWidth = 640;
            body.style.unityTextAlign = TextAnchor.UpperLeft;
            body.style.backgroundColor = new Color(0f, 0f, 0f, 0.35f);
            body.style.paddingLeft = body.style.paddingRight = body.style.paddingTop = body.style.paddingBottom = 20;
            Round(body, 10);
            body.style.marginBottom = 28;
            _howToPage.Add(body);
            _howToPage.Add(MenuButton("Back", () => ShowHowTo(false)));
            screen.Add(_howToPage);
        
            _settingsPage = Page();
            _settingsPage.style.display = DisplayStyle.None;
            _settingsPage.Add(SettingsPanel.Create(() => ShowSettings(false), MenuButton));
            screen.Add(_settingsPage);
        }

        private void AddStars(VisualElement parent)
        {
            var rng = new System.Random(7);
            for (int i = 0; i < stars; i++)
            {
                float size = 1f + (float)rng.NextDouble() * 2.5f;
                var star = new VisualElement { pickingMode = PickingMode.Ignore };
                star.style.position = Position.Absolute;
                star.style.left = Length.Percent((float)rng.NextDouble() * 100f);
                star.style.top = Length.Percent((float)rng.NextDouble() * 100f);
                star.style.width = star.style.height = size;
                star.style.backgroundColor = new Color(1f, 1f, 1f, 0.2f + (float)rng.NextDouble() * 0.7f);
                Round(star, size);
                parent.Add(star);
            }
        }

        private Button MenuButton(string text, System.Action onClick)
        {
            var button = new Button(onClick) { text = text };
            button.style.width = 280;
            button.style.height = 54;
            button.style.marginTop = button.style.marginBottom = 7;
            button.style.fontSize = 22;
            button.style.color = Color.white;
            button.style.backgroundColor = ButtonColor;
            button.style.borderLeftWidth = button.style.borderRightWidth =
                button.style.borderTopWidth = button.style.borderBottomWidth = 2;
            Color border = accent;
            border.a = 0.6f;
            button.style.borderLeftColor = button.style.borderRightColor =
                button.style.borderTopColor = button.style.borderBottomColor = border;
            Round(button, 10);

            button.RegisterCallback<PointerEnterEvent>(_ => button.style.backgroundColor = ButtonHover);
            button.RegisterCallback<PointerLeaveEvent>(_ => button.style.backgroundColor = ButtonColor);
            return button;
        }

        private static VisualElement Fill()
        {
            var e = new VisualElement();
            e.style.position = Position.Absolute;
            e.style.left = e.style.right = e.style.top = e.style.bottom = 0;
            return e;
        }

        private static VisualElement Page()
        {
            VisualElement page = Fill();
            page.style.justifyContent = Justify.Center;
            page.style.alignItems = Align.Center;
            return page;
        }

        private static Label Text(string text, int size, bool bold)
        {
            var label = new Label(text) { pickingMode = PickingMode.Ignore };
            label.style.fontSize = size;
            label.style.color = Color.white;
            label.style.whiteSpace = WhiteSpace.Normal;
            label.style.unityTextAlign = TextAnchor.MiddleCenter;
            if (bold) label.style.unityFontStyleAndWeight = FontStyle.Bold;
            return label;
        }

        private static void Round(VisualElement e, float radius)
        {
            e.style.borderTopLeftRadius = e.style.borderTopRightRadius =
                e.style.borderBottomLeftRadius = e.style.borderBottomRightRadius = radius;
        }
    }
}