using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace TheLastSignal.EditorTools
{
    /// <summary>
    /// Play Mode screenshots of the main camera plus every overlay canvas at an exact resolution, for UI review at
    /// 720p, 1080p and 1440p regardless of the Game view size. The scene is rendered with post-processing; the
    /// canvases are temporarily moved to a camera without post-processing and composited in linear space.
    /// </summary>
    public static class UiScreenshotTool
    {
        public const string Folder = "Logs/QUALITY-04/screens";
        private const int UiLayer = 5;

        [MenuItem("The Last Signal/UI/Capture UI Screenshots (Play Mode)")]
        public static void CaptureAllResolutions()
        {
            if (!EditorApplication.isPlaying)
            {
                Debug.LogError("[UiScreenshot] Enter Play Mode first.");
                return;
            }
            string scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            foreach (Vector2Int size in new[] { new Vector2Int(1280, 720), new Vector2Int(1920, 1080), new Vector2Int(2560, 1440) })
                Capture($"{scene}_{size.y}p", size.x, size.y);
        }

        /// <summary>Writes Logs/QUALITY-04/screens/{name}.png and returns its path, or null without a main camera.</summary>
        public static string Capture(string name, int width, int height)
        {
            Camera main = Camera.main;
            if (!main)
                return null;
            var overlays = new List<Canvas>();
            foreach (Canvas canvas in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
                if (canvas.isRootCanvas && canvas.renderMode == RenderMode.ScreenSpaceOverlay && canvas.isActiveAndEnabled)
                    overlays.Add(canvas);

            var uiObject = new GameObject("UiScreenshotCamera") { hideFlags = HideFlags.HideAndDontSave };
            var uiCamera = uiObject.AddComponent<Camera>();
            uiCamera.clearFlags = CameraClearFlags.SolidColor;
            uiCamera.backgroundColor = Color.clear;
            uiCamera.cullingMask = 1 << UiLayer;
            uiCamera.enabled = false;
            uiObject.AddComponent<UniversalAdditionalCameraData>().renderPostProcessing = false;

            var layers = new Dictionary<GameObject, int>();
            var orders = new Dictionary<Canvas, int>();
            foreach (Canvas canvas in overlays)
            {
                foreach (Transform t in canvas.GetComponentsInChildren<Transform>(true))
                {
                    layers[t.gameObject] = t.gameObject.layer;
                    t.gameObject.layer = UiLayer;
                }
                orders[canvas] = canvas.sortingOrder;
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = uiCamera;
                canvas.planeDistance = 1f;
            }
            int mask = main.cullingMask;
            main.cullingMask = mask & ~(1 << UiLayer);

            var scene = new RenderTexture(width, height, 24);
            var ui = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
            Texture2D sceneTexture = null, uiTexture = null;
            try
            {
                main.targetTexture = scene;
                main.Render();
                main.targetTexture = null;
                uiCamera.targetTexture = ui;
                Canvas.ForceUpdateCanvases();
                uiCamera.Render();
                uiCamera.Render();
                uiCamera.targetTexture = null;
                sceneTexture = Read(scene);
                uiTexture = Read(ui);
                Color[] back = sceneTexture.GetPixels();
                Color[] front = uiTexture.GetPixels();
                // UI output is premultiplied: out = ui + scene * (1 - alpha), done in linear space.
                for (int i = 0; i < back.Length; i++)
                {
                    Color s = back[i].linear, u = front[i].linear;
                    float a = front[i].a;
                    back[i] = new Color(u.r + s.r * (1f - a), u.g + s.g * (1f - a), u.b + s.b * (1f - a), 1f).gamma;
                }
                sceneTexture.SetPixels(back);
                sceneTexture.Apply();
                Directory.CreateDirectory(Folder);
                string path = Path.Combine(Folder, name + ".png");
                File.WriteAllBytes(path, sceneTexture.EncodeToPNG());
                return Path.GetFullPath(path);
            }
            finally
            {
                main.targetTexture = null;
                main.cullingMask = mask;
                foreach (Canvas canvas in overlays)
                {
                    if (!canvas) continue;
                    canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                    canvas.worldCamera = null;
                    canvas.sortingOrder = orders[canvas];
                }
                foreach (var pair in layers)
                    if (pair.Key) pair.Key.layer = pair.Value;
                Object.DestroyImmediate(uiObject);
                scene.Release();
                ui.Release();
                if (sceneTexture) Object.DestroyImmediate(sceneTexture);
                if (uiTexture) Object.DestroyImmediate(uiTexture);
            }
        }

        private static Texture2D Read(RenderTexture source)
        {
            var texture = new Texture2D(source.width, source.height, TextureFormat.RGBA32, false);
            RenderTexture.active = source;
            texture.ReadPixels(new Rect(0, 0, source.width, source.height), 0, 0);
            texture.Apply();
            RenderTexture.active = null;
            return texture;
        }
    }
}
