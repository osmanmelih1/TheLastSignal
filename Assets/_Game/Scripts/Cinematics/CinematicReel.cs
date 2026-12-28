using UnityEngine;
using UnityEngine.Rendering;

namespace TheLastSignal.Cinematics
{
    /// <summary>
    /// Everything one cinematic is made of. The tables are Hayrunisa's deliveries, byte for byte: a new version replaces the
    /// file and nothing else.
    /// </summary>
    [CreateAssetMenu(menuName = "The Last Signal/Cinematic reel", fileName = "CinematicReel")]
    public sealed class CinematicReel : ScriptableObject
    {
        [SerializeField, Min(1f)] private float seconds = 25f;
        [Header("Delivered tables")]
        [SerializeField] private TextAsset cameraTable = null;
        [SerializeField] private TextAsset movement = null;
        [SerializeField] private TextAsset lights = null;
        [SerializeField] private TextAsset focus = null;
        [SerializeField] private TextAsset black = null;
        [SerializeField] private TextAsset voices = null;
        [SerializeField] private TextAsset subtitles = null;
        [Tooltip("Music and effects of all cinematics. Only the rows of this scene name are used.")]
        [SerializeField] private TextAsset effects = null;
        [SerializeField] private string scene = "acilis";
        [Tooltip("The second of the cinematic at which the clock of the subtitle table starts.")]
        [SerializeField, Min(0f)] private float subtitlesFrom = 0f;
        [Header("Optional tables")]
        [Tooltip("Camera of the last shot, measured from the moving aircraft along the axes of the world.")]
        [SerializeField] private TextAsset closing = null;
        [SerializeField] private TextAsset title = null;
        [Header("Animator states: the prefix and the name of the shot")]
        [SerializeField] private string playerStates = "Player_Open_";
        [SerializeField] private string companionStates = "Companion_Open_";
        [SerializeField] private string faceState = "Face_OPC_Performance";
        [Header("Sound and picture")]
        [SerializeField] private AudioClip[] clips = null;
        [Tooltip("Shadows, exposure and depth of field. The tables set the values.")]
        [SerializeField] private VolumeProfile look = null;

        internal float Seconds => seconds;
        internal TextAsset CameraTable => cameraTable;
        internal TextAsset Movement => movement;
        internal TextAsset Lights => lights;
        internal TextAsset Focus => focus;
        internal TextAsset Black => black;
        internal TextAsset Voices => voices;
        internal TextAsset Subtitles => subtitles;
        internal TextAsset Effects => effects;
        internal string Scene => scene;
        internal float SubtitlesFrom => subtitlesFrom;
        internal TextAsset Closing => closing;
        internal TextAsset Title => title;
        internal string PlayerStates => playerStates;
        internal string CompanionStates => companionStates;
        internal string FaceState => faceState;
        internal VolumeProfile Look => look;

        internal AudioClip Clip(string file)
        {
            string name = file.EndsWith(".wav") ? file.Substring(0, file.Length - 4) : file;
            foreach (AudioClip clip in clips)
                if (clip && clip.name == name) return clip;
            return null;
        }

        internal bool IsComplete => cameraTable && movement && lights && focus && black && voices && subtitles && effects && look && clips != null;
    }
}
