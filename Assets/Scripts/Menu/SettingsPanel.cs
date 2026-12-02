using System;
using Puzzle.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace Puzzle.Menu
{
    public static class SettingsPanel
    {
        public static VisualElement Create(Action onBack, Func<string, Action, Button> makeButton)
        {
            var page = new VisualElement();
            page.style.alignItems = Align.Center;

            Label title = Text("Settings", 34, true);
            title.style.marginBottom = 18;
            page.Add(title);

            page.Add(SliderRow("Zoom sensitivity",
                GameSettings.MinZoomSensitivity, GameSettings.MaxZoomSensitivity,
                () => GameSettings.ZoomSensitivity, value => GameSettings.ZoomSensitivity = value,
                value => $"{value:0.00}x"));

            Label hint = Text("Lower this if zooming feels too fast!", 14, false);
            hint.style.opacity = 0.7f;
            hint.style.marginBottom = 22;
            page.Add(hint);

            page.Add(makeButton("Back", onBack));
            return page;
        }

        private static VisualElement SliderRow(string name, float min, float max,
            Func<float> read, Action<float> write, Func<float, string> format)
        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            row.style.width = 440;
            row.style.marginBottom = 6;

            Label label = Text(name, 18, false);
            label.style.width = 170;
            label.style.unityTextAlign = TextAnchor.MiddleLeft;

            var slider = new Slider(min, max) { value = read() };
            slider.style.flexGrow = 1;

            Label value = Text(format(read()), 18, false);
            value.style.width = 64;
            value.style.unityTextAlign = TextAnchor.MiddleRight;

            slider.RegisterValueChangedCallback(e =>
            {
                write(e.newValue);
                value.text = format(e.newValue);
            });

            row.RegisterCallback<AttachToPanelEvent>(_ => slider.SetValueWithoutNotify(read()));

            row.Add(label);
            row.Add(slider);
            row.Add(value);
            return row;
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
    }
}