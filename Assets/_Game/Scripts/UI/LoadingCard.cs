using TheLastSignal.Game;
using UnityEngine;
using UnityEngine.UI;

namespace TheLastSignal.UI
{
    /// <summary>
    /// Chapter name and one piece of advice on the black of a scene change. It names no percentage, because Unity gives none
    /// that would be true, and it is gone before the picture comes back.
    /// </summary>
    [DisallowMultipleComponent]
    internal sealed class LoadingCard : MonoBehaviour
    {
        private const float FadeSeconds = 0.25f;
        private CanvasGroup group;
        private Text number, tip;
        private RectTransform title;
        private RectTransform[] bars;
        private string shown;

        internal static LoadingCard Create(Transform curtain)
        {
            RectTransform root = UiTheme.Rect("Loading", curtain);
            UiTheme.Stretch(root);
            var card = root.gameObject.AddComponent<LoadingCard>();
            card.group = root.gameObject.AddComponent<CanvasGroup>();
            card.group.alpha = 0f;
            card.group.blocksRaycasts = card.group.interactable = false;
            card.number = UiTheme.Label("Number", root, "", 24, TextAnchor.LowerLeft, UiTheme.Accent, FontStyle.Bold);
            UiTheme.Place(card.number.rectTransform, Vector2.zero, Vector2.zero, new Vector2(150f, 292f), new Vector2(900f, 34f));
            card.tip = UiTheme.Label("Tip", root, "", 26, TextAnchor.UpperLeft, UiTheme.Idle);
            UiTheme.Place(card.tip.rectTransform, Vector2.zero, Vector2.zero, new Vector2(150f, 130f), new Vector2(1100f, 40f));
            card.bars = new RectTransform[24];
            for (int i = 0; i < card.bars.Length; i++)
            {
                Image bar = UiTheme.Rect("Bar", root).gameObject.AddComponent<Image>();
                bar.color = UiTheme.Accent;
                bar.raycastTarget = false;
                card.bars[i] = bar.rectTransform;
                UiTheme.Place(bar.rectTransform, new Vector2(1f, 0f), new Vector2(0.5f, 0.5f), new Vector2(-150f - 8f * i, 150f), new Vector2(4f, 4f));
            }
            return card;
        }

        private static (string number, string name, string tip) Describe(string scene) => scene switch
        {
            "ForgottenCity" => ("CHAPTER I", "FORGOTTEN CITY", "Running is loud. What hunts here listens."),
            "SilentHospital" => ("CHAPTER II", "SILENT HOSPITAL", "Crouch, and a Listener may pass without noticing you."),
            "Awakening" => ("CHAPTER III", "AWAKENING", "A thrown bottle draws them to where it breaks."),
            "LastSignal" => ("CHAPTER IV", "THE LAST SIGNAL", "Gather what you can before you call for help."),
            _ => (null, null, null)
        };

        private void Show(string scene)
        {
            shown = scene;
            (string chapter, string name, string advice) = Describe(scene);
            if (name == null) return;
            number.text = chapter;
            tip.text = advice;
            if (title) Destroy(title.gameObject);
            title = UiTheme.Spaced("Name", transform, name, 56, 0.2f, TextAnchor.MiddleLeft, UiTheme.Text, FontStyle.Bold, false);
            UiTheme.Place(title, Vector2.zero, Vector2.zero, new Vector2(148f, 200f), new Vector2(1500f, 76f));
        }

        private void Update()
        {
            string scene = SceneFlow.Loading;
            if (scene != null && scene != shown) Show(scene);
            bool wanted = scene != null && Describe(scene).name != null;
            group.alpha = Mathf.MoveTowards(group.alpha, wanted ? 1f : 0f, Time.unscaledDeltaTime / FadeSeconds);
            if (!wanted && group.alpha <= 0f) shown = null;
            if (group.alpha <= 0f) return;
            for (int i = 0; i < bars.Length; i++)
                bars[i].sizeDelta = new Vector2(4f, 4f + 22f * Mathf.PerlinNoise(i * 0.31f, Time.unscaledTime * 1.8f));
        }
    }
}
