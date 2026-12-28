using TheLastSignal.Game;
using UnityEngine;
using UnityEngine.UI;

namespace TheLastSignal.UI
{
    /// <summary>
    /// Persistent full-screen black overlay for scene transitions. Follows <see cref="SceneFlow.FadeRequested"/> and
    /// can fade in from black when a chapter starts. Runs on unscaled time and never blocks input.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ScreenFader : MonoBehaviour
    {
        private static ScreenFader instance;
        private Image curtain;
        private float from, to, duration, startTime;

        public static float Alpha => instance && instance.curtain ? instance.curtain.color.a : 0f;

        public static ScreenFader Instance
        {
            get
            {
                if (instance)
                    return instance;
                var go = new GameObject("ScreenFader");
                DontDestroyOnLoad(go);
                instance = go.AddComponent<ScreenFader>();
                instance.Build();
                return instance;
            }
        }

        /// <summary>Starts fully black and fades to clear, for the first frame of a scene.</summary>
        public static void FadeInFromBlack(float seconds)
        {
            ScreenFader fader = Instance;
            fader.SetAlpha(1f);
            fader.FadeTo(0f, seconds);
        }

        /// <summary>Fades the curtain to a target alpha, without the music dip of a menu-level scene change.</summary>
        public static void Fade(float target, float seconds) => Instance.FadeTo(target, seconds);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            SceneFlow.FadeRequested -= OnFadeRequested;
            SceneFlow.FadeRequested += OnFadeRequested;
        }

        private static void OnFadeRequested(float target, float seconds) => Instance.FadeTo(target, seconds);

        private void FadeTo(float target, float seconds)
        {
            from = curtain.color.a;
            to = target;
            duration = Mathf.Max(0.01f, seconds);
            startTime = Time.unscaledTime;
            enabled = true;
        }

        private void Update()
        {
            float t = Mathf.Clamp01((Time.unscaledTime - startTime) / duration);
            SetAlpha(Mathf.Lerp(from, to, t * t * (3f - 2f * t)));
            if (t >= 1f)
                enabled = false;
        }

        private void SetAlpha(float alpha)
        {
            curtain.color = new Color(0f, 0f, 0f, alpha);
            curtain.enabled = alpha > 0.001f;
        }

        private void Build()
        {
            UiTheme.SetupCanvas(gameObject, 1000);
            Destroy(GetComponent<GraphicRaycaster>());
            curtain = UiTheme.Fill("Curtain", transform, Color.clear);
            LoadingCard.Create(transform);
            SetAlpha(0f);
            enabled = false;
        }
    }
}
