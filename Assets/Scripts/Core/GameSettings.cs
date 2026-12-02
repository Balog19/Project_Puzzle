using System;
using UnityEngine;

namespace Puzzle.Core
{
    public static class GameSettings
    {
        public const float MinZoomSensitivity = 0.01f;
        public const float MaxZoomSensitivity = 2f;

        private const string ZoomKey = "Settings.ZoomSensitivity";
        public static event Action Changed;

        private static float? _zoomSensitivity;
        public static float ZoomSensitivity
        {
            get
            {
                if (!_zoomSensitivity.HasValue) _zoomSensitivity = PlayerPrefs.GetFloat(ZoomKey, 1f);
                return _zoomSensitivity.Value;
            }
            set
            {
                value = Mathf.Clamp(value, MinZoomSensitivity, MaxZoomSensitivity);
                if (Mathf.Approximately(value, ZoomSensitivity)) return;

                _zoomSensitivity = value;
                PlayerPrefs.SetFloat(ZoomKey, value);
                PlayerPrefs.Save();
                Changed?.Invoke();
            }
        }
    }
}