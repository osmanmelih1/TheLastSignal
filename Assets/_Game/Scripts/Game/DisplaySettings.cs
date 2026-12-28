using System;
using System.Collections.Generic;
using UnityEngine;

namespace TheLastSignal.Game
{
    /// <summary>Borderless desktop or a window that leaves room for the title bar.</summary>
    public static class DisplaySettings
    {
        private const string ModeKey = "TLS.Display.Windowed";
        private const string WidthKey = "TLS.Display.Width";
        private const string HeightKey = "TLS.Display.Height";

        public static Vector2Int Desktop
        {
            get
            {
                DisplayInfo display = Screen.mainWindowDisplayInfo;
                return new Vector2Int(display.width, display.height);
            }
        }

        public static List<Vector2Int> Sizes(bool windowed)
        {
            Vector2Int desktop = Desktop;
            var sizes = new List<Vector2Int>();
            void Add(int width, int height)
            {
                var size = new Vector2Int(width, height);
                if (width < 960 || height < 540 || width > desktop.x || height > desktop.y ||
                    (windowed && (width > desktop.x - 32 || height > desktop.y - 80)) || sizes.Contains(size))
                    return;
                sizes.Add(size);
            }

            foreach (Resolution resolution in Screen.resolutions)
                Add(resolution.width, resolution.height);
            if (windowed)
            {
                Add(960, 540);
                Add(1280, 720);
                Add(1600, 900);
                if (sizes.Count == 0)
                    sizes.Add(new Vector2Int(desktop.x * 4 / 5, desktop.y * 4 / 5));
            }
            else if (!sizes.Contains(desktop))
                sizes.Add(desktop);
            sizes.Sort((a, b) => a.x == b.x ? a.y.CompareTo(b.y) : a.x.CompareTo(b.x));
            return sizes;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Restore()
        {
            if (Application.platform != RuntimePlatform.WindowsPlayer || Application.isBatchMode)
                return;
            // Explicit launch dimensions take precedence for this session only.
            foreach (string arg in Environment.GetCommandLineArgs())
                if (arg is "-screen-width" or "-screen-height" or "-screen-fullscreen" or "-window-mode")
                    return;

            bool windowed = PlayerPrefs.GetInt(ModeKey, 0) == 1;
            var size = new Vector2Int(PlayerPrefs.GetInt(WidthKey), PlayerPrefs.GetInt(HeightKey));
            var sizes = Sizes(windowed);
            Apply(windowed, sizes.Contains(size) ? size : sizes[^1], false);
        }

        public static void Apply(bool windowed, Vector2Int size, bool save = true)
        {
            if (Application.platform != RuntimePlatform.WindowsPlayer || size.x <= 0 || size.y <= 0)
                return;
            var mode = windowed ? FullScreenMode.Windowed : FullScreenMode.FullScreenWindow;
            if (Screen.fullScreenMode != mode || Screen.width != size.x || Screen.height != size.y)
                Screen.SetResolution(size.x, size.y, mode);
            if (!save) return;

            // Zero tracks the current desktop when the player moves to a different monitor.
            if (!windowed && size == Desktop) size = Vector2Int.zero;
            PlayerPrefs.SetInt(ModeKey, windowed ? 1 : 0);
            PlayerPrefs.SetInt(WidthKey, size.x);
            PlayerPrefs.SetInt(HeightKey, size.y);
            PlayerPrefs.Save();
        }
    }
}
