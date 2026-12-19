using System;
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

        private PlayerMotor motor;
        private PlayerCamera playerCamera;

        public GameState State { get; private set; } = GameState.Playing;
        public bool IsPlaying => State == GameState.Playing;
        public bool IsOver => State == GameState.Won || State == GameState.Lost;
        public Health PlayerHealth => playerHealth;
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
            // Entering from a previous chapter, or restarting this one, restores the state held at chapter entry.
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

        public bool Pause() => State == GameState.Playing && ChangeState(GameState.Paused);
        public bool Resume() => State == GameState.Paused && ChangeState(GameState.Playing);

        /// <summary>Ends the level in victory. Ignored after defeat or a previous victory.</summary>
        public bool Win() => !IsOver && ChangeState(GameState.Won);

        /// <summary>Ends the level in defeat. Ignored after victory or a previous defeat.</summary>
        public bool Lose() => !IsOver && ChangeState(GameState.Lost);

        /// <summary>
        /// Reloads the active scene, which resets every level object to its saved state. The player gets the state
        /// held when this chapter was entered (see <see cref="ChapterCarryOver"/>), or the fresh state for a new game.
        /// </summary>
        public void Restart()
        {
            Time.timeScale = 1f;
            AudioListener.pause = false;
            Scene scene = SceneManager.GetActiveScene();
            if (scene.buildIndex >= 0)
            {
                SceneManager.LoadScene(scene.buildIndex);
                return;
            }
#if UNITY_EDITOR
            // Scenes outside Build Settings can only be reloaded through the editor API.
            UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(scene.path,
                new LoadSceneParameters(LoadSceneMode.Single));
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
            bool playing = next == GameState.Playing;
            // Won and Lost freeze the level so no later hit or objective can change the outcome.
            Time.timeScale = playing ? 1f : 0f;
            AudioListener.pause = next == GameState.Paused;
            if (motor)
                motor.SetInputEnabled(playing);
            // Disabled camera input releases and shows the cursor; enabling it locks the cursor again.
            if (playerCamera)
                playerCamera.SetInputEnabled(playing);
        }
    }
}
