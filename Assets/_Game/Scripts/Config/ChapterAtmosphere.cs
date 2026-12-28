using UnityEngine;

namespace TheLastSignal.Config
{
    /// <summary>
    /// The light and air of one chapter in one place: ambient light, fog, reflections and the sun or moon. The file
    /// name is the scene name, in Config/Resources/Atmosphere, so no scene has to be edited or shared to change it. A
    /// chapter without a file keeps the values of its own scene. ChapterScene reads it; only the chapter the player is
    /// in is ever shown. The colour grade stays in the Volume profiles (Art/Rendering/Volumes).
    /// Files with another ending, such as LastSignal_Night, are kept for comparison and are not used by the game.
    /// </summary>
    [CreateAssetMenu(menuName = "The Last Signal/Chapter Atmosphere")]
    public sealed class ChapterAtmosphere : ScriptableObject
    {
        [SerializeField, TextArea(2, 5), Tooltip("The intended picture, for whoever builds this chapter. Not used by the game.")]
        private string direction = "";

        [SerializeField, Tooltip("Optional sky instead of the one of the scene. Indoors: empty.")]
        private Material skybox = null;

        [Header("Ambient light")]
        [SerializeField, ColorUsage(false, true)] private Color sky = Color.grey;
        [SerializeField, ColorUsage(false, true)] private Color equator = Color.grey;
        [SerializeField, ColorUsage(false, true)] private Color ground = Color.grey;
        [SerializeField, Range(0f, 1f)] private float reflections = 1f;

        [Header("Fog")]
        [SerializeField, ColorUsage(false)] private Color fog = Color.grey;
        [SerializeField, Range(0f, 0.1f)] private float fogDensity = 0.01f;

        [Header("Sun or moon")]
        [SerializeField, ColorUsage(false)] private Color keyColor = Color.white;
        [SerializeField, Min(0f)] private float keyIntensity = 1f;

        public string Direction => direction;
        public Material Skybox => skybox;
        public Color Sky => sky;
        public Color Equator => equator;
        public Color Ground => ground;
        public float Reflections => reflections;
        public Color Fog => fog;
        public float FogDensity => fogDensity;
        public Color KeyColor => keyColor;
        public float KeyIntensity => keyIntensity;

        /// <summary>The file of that chapter, or null.</summary>
        public static ChapterAtmosphere For(string chapter) => Resources.Load<ChapterAtmosphere>("Atmosphere/" + chapter);
    }
}
