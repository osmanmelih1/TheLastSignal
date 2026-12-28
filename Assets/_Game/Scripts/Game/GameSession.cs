using System;
using TheLastSignal.AI;
using TheLastSignal.Combat;
using TheLastSignal.Player;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace TheLastSignal.Game
{
    public enum GameState
    {
        Playing,
        Paused,
        Won,
        Lost
    }

    /// <summary>
    /// Central game state for a level. Owns pause, time scale, player input permission and cursor, and the
    /// final Won or Lost outcome. Won and Lost are final until <see cref="Restart"/>.
    /// </summary>
    // Start runs before HUD and objective Start so a carried-over chapter state is in place for their snapshots.
    [DefaultExecutionOrder(-50)]
    [DisallowMultipleComponent]
    public sealed class GameSession : MonoBehaviour
    {
        [Tooltip("Leave empty to use the object tagged Player.")]
        [SerializeField] private Health playerHealth;
        [Tooltip("Optional. The player is moved here when the level starts.")]
        [SerializeField] private Transform playerSpawn;
        [Tooltip("Shared wave admission limit, including active scene residents. 0 disables the chapter limit.")]
        [SerializeField, Min(0)] private int maxActiveEnemies;

        public int ActiveEnemyCount => NpcBrain.CountActiveIn(gameObject.scene);
        public bool HasEnemySlot => maxActiveEnemies <= 0 || ActiveEnemyCount < maxActiveEnemies;

        /// <summary>The values that belong to a chapter and not to the running session.</summary>
        internal readonly struct ChapterSettings
        {
            public readonly Transform Spawn;
            public readonly int MaxActiveEnemies;

            public ChapterSettings(Transform spawn, int maxActiveEnemies)
            {
                Spawn = spawn;
                MaxActiveEnemies = maxActiveEnemies;
            }
        }

        internal ChapterSettings Settings => new(playerSpawn, maxActiveEnemies);

        /// <summary>
        /// Continues this session in the chapter the player has just walked into. State, player and time stay as they
        /// are; a later restart reloads the new chapter, because this object now belongs to its scene.
        /// </summary>
        internal void EnterChapter(ChapterSettings chapter)
        {
            playerSpawn = chapter.Spawn;
            maxActiveEnemies = chapter.MaxActiveEnemies;
        }

        private PlayerMotor motor;
        private PlayerCamera playerCamera;
        private float pace = 1f;

        public GameState State { get; private set; } = GameState.Playing;
        public bool IsPlaying => State == GameState.Playing;
        public bool IsOver => State == GameState.Won || State == GameState.Lost;
        /// <summary>True from the request for a restart until the scene is replaced. Nothing may win or start any more.</summary>
        internal bool IsRestarting { get; private set; }
        public Health PlayerHealth => playerHealth;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        public Transform PlayerSpawn => playerSpawn;
#endif
        /// <summary>Set by the interface while one of its pages (such as Settings) owns the Escape key.</summary>
        public bool UiHandlesEscape { get; set; }

        public event Action<GameState, GameState> StateChanged;

        private void Awake()
        {
            if (!playerHealth)
            {
                GameObject player = GameObject.FindWithTag("Player");
                if (player)
                    playerHealth = player.GetComponent<Health>();
            }

            if (!playerHealth)
            {
                Debug.LogError("GameSession requires the player's Health.", this);
                enabled = false;
                return;
            }

            motor = playerHealth.GetComponent<PlayerMotor>();
            playerCamera = playerHealth.GetComponent<PlayerCamera>();
            // The session owns Escape: it pauses instead of only releasing the cursor.
            if (playerCamera)
                playerCamera.EscapeReleasesCursor = false;
        }

        private void OnEnable()
        {
            if (playerHealth)
                playerHealth.OnDied += HandlePlayerDied;
        }

        private void OnDisable()
        {
            if (playerHealth)
                playerHealth.OnDied -= HandlePlayerDied;
        }

        private void Start()
        {
            if (maxActiveEnemies > 0 && ActiveEnemyCount > maxActiveEnemies)
                Debug.LogWarning($"Scene starts above its enemy limit ({ActiveEnemyCount}/{maxActiveEnemies}). " +
                                 "Residents are preserved. Wave entries will wait.", this);
            // Restarting a chapter that was entered on foot restores the state held at its entry.
            if (ChapterCarryOver.TryGet(SceneManager.GetActiveScene().name, out PlayerSnapshot snapshot))
                snapshot.ApplyTo(playerHealth, playerHealth.GetComponent<Inventory>());
            if (playerSpawn && motor)
                motor.Teleport(playerSpawn.position, playerSpawn.eulerAngles.y);
            ApplyState(GameState.Playing);
        }

        private void OnDestroy()
        {
            // Never leave the editor or the next scene frozen or muted.
            Time.timeScale = 1f;
            AudioListener.pause = false;
        }

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null || SceneFlow.IsTransitioning)
                return;

            if (keyboard.escapeKey.wasPressedThisFrame && !UiHandlesEscape)
            {
                if (State == GameState.Playing) Pause();
                else if (State == GameState.Paused) Resume();
            }
            else if (keyboard.rKey.wasPressedThisFrame && State != GameState.Playing && !UiHandlesEscape)
                Restart();
        }

        /// <summary>
        /// Speed of play, for the short slow motion while the player chooses equipment. It belongs to play only: every
        /// change of state (pause, victory, defeat, resume) and a restart return to normal speed.
        /// </summary>
        public void SetPace(float value)
        {
            if (!IsPlaying) return;
            pace = Mathf.Clamp(value, 0.05f, 1f);
            Time.timeScale = pace;
        }

        public bool Pause() => State == GameState.Playing && ChangeState(GameState.Paused);
        public bool Resume() => State == GameState.Paused && ChangeState(GameState.Playing);

        /// <summary>Ends the level in victory. Ignored after defeat or a previous victory.</summary>
        public bool Win()
        {
            if (IsOver || IsRestarting)
                return false;
            // A chapter with a rescue is only won by a living player whose last objective is really done.
            if (TryGetComponent(out ObjectiveSystem objectives) && objectives.HasEvacuation &&
                (!objectives.IsComplete || !IsPlaying || SceneFlow.IsTransitioning || !playerHealth || playerHealth.IsDead))
                return false;
            return ChangeState(GameState.Won);
        }

        /// <summary>Ends the level in defeat. Ignored after victory or a previous defeat.</summary>
        public bool Lose() => !IsOver && ChangeState(GameState.Lost);

        /// <summary>
        /// Reloads the active scene, which resets every level object to its saved state. The player gets the state
        /// held when this chapter was entered (see <see cref="ChapterCarryOver"/>), or the fresh state for a new game.
        /// </summary>
        public void Restart()
        {
            // The buttons call this directly. A click during the fade to another scene must not start a second load.
            if (IsRestarting || SceneFlow.IsTransitioning)
                return;
            pace = Time.timeScale = 1f;
            AudioListener.pause = false;
            Scene scene = gameObject.scene;
            // The chapter's world returns to its entry checkpoint together with the carried player state.
            WorldState.DiscardUncommitted();
            if (scene.buildIndex >= 0)
            {
                int index = scene.buildIndex;
                IsRestarting = true;
                ChapterStreamer.RunWhenIdle(() => SceneManager.LoadScene(index));
                return;
            }
#if UNITY_EDITOR
            // Scenes outside Build Settings can only be reloaded through the editor API.
            string path = scene.path;
            IsRestarting = true;
            ChapterStreamer.RunWhenIdle(() => UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(path,
                new LoadSceneParameters(LoadSceneMode.Single)));
#else
            Debug.LogError($"Scene {scene.name} is not in Build Settings and cannot be restarted.", this);
#endif
        }

        private void HandlePlayerDied() => Lose();

        private bool ChangeState(GameState next)
        {
            GameState previous = State;
            ApplyState(next);
            StateChanged?.Invoke(previous, next);
            return true;
        }

        private void ApplyState(GameState next)
        {
            State = next;
            pace = 1f;
            bool playing = next == GameState.Playing;
            // Won and Lost freeze the level so no later hit or objective can change the outcome.
            Time.timeScale = playing ? pace : 0f;
            AudioListener.pause = next == GameState.Paused;
            if (motor)
                motor.SetInputEnabled(playing);
            // Disabled camera input releases and shows the cursor; enabling it locks the cursor again.
            if (playerCamera)
                playerCamera.SetInputEnabled(playing);
        }
    }
}
