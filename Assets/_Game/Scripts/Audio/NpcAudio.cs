using TheLastSignal.AI;
using TheLastSignal.Combat;
using TheLastSignal.Game;
using UnityEngine;
using UnityEngine.AI;

namespace TheLastSignal.Audio
{
    /// <summary>
    /// Voice of one NPC, added at runtime by the <see cref="AudioDirector"/>. It only observes the brain's public
    /// events and state; it owns no AudioSource and never publishes to the <see cref="SoundBus"/>, so AI hearing
    /// is unchanged. Runner and Listener each have their own idle, detection, chase, attack, death and step sounds.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class NpcAudio : MonoBehaviour
    {
        private NpcBrain brain;
        private Health health;
        private NavMeshAgent agent;
        private GameSession session;
        private bool listenerKind;
        private int lastHealth;
        private float nextVocal, stepTimer;
        private bool deathPlayed;

        public bool IsDead => !brain || brain.IsDead;
        public NpcState State => brain ? brain.State : NpcState.Dead;
        public bool IsListener => listenerKind;

        private SoundCue Idle => listenerKind ? SoundCue.ListenerIdle : SoundCue.RunnerIdle;
        private SoundCue Detect => listenerKind ? SoundCue.ListenerDetect : SoundCue.RunnerDetect;
        private SoundCue Chase => listenerKind ? SoundCue.ListenerChase : SoundCue.RunnerChase;
        private SoundCue Attack => listenerKind ? SoundCue.ListenerAttack : SoundCue.RunnerAttack;
        private SoundCue Death => listenerKind ? SoundCue.ListenerDeath : SoundCue.RunnerDeath;
        private SoundCue Step => listenerKind ? SoundCue.ListenerStep : SoundCue.RunnerStep;

        private void Awake()
        {
            brain = GetComponent<NpcBrain>();
            health = GetComponent<Health>();
            agent = GetComponent<NavMeshAgent>();
            listenerKind = brain is ListenerBrain;
            session = FindFirstObjectByType<GameSession>();
            if (health) lastHealth = health.Current;
            nextVocal = Time.time + Random.Range(1f, 5f);
        }

        // Wave NPCs can already be hunting when their voice is attached.
        private void Start()
        {
            if (brain && brain.State is NpcState.Chase or NpcState.Attack)
            {
                Emit(Detect);
                nextVocal = Time.time + Random.Range(0.5f, 0.9f);
            }
        }

        private void OnEnable()
        {
            if (brain)
            {
                brain.StateChanged += HandleState;
                brain.AttackStarted += HandleAttack;
            }
            if (health)
            {
                health.OnChanged += HandleHealth;
                health.OnDied += HandleDied;
            }
            AudioDirector.Instance?.Register(this);
        }

        private void OnDisable()
        {
            if (brain)
            {
                brain.StateChanged -= HandleState;
                brain.AttackStarted -= HandleAttack;
            }
            if (health)
            {
                health.OnChanged -= HandleHealth;
                health.OnDied -= HandleDied;
            }
            AudioDirector.Instance?.Unregister(this);
        }

        private bool Audible => AudioDirector.Instance && (!session || session.IsPlaying);

        private void Emit(SoundCue cue, float volume = 1f)
        {
            if (Audible)
                AudioDirector.Instance.Play(cue, transform.position + Vector3.up * 1.4f, transform, volume);
        }

        private void HandleState(NpcState previous, NpcState next)
        {
            if (next == NpcState.Chase && previous is not (NpcState.Attack or NpcState.Chase))
            {
                Emit(Detect);
                nextVocal = Time.time + Random.Range(0.6f, 1f);
            }
            else if (next is NpcState.Listen or NpcState.Investigate && previous == NpcState.Patrol)
            {
                Emit(Idle, 0.9f);
                nextVocal = Time.time + Random.Range(2f, 4f);
            }
        }

        private void HandleAttack() => Emit(Attack);

        private void HandleHealth(int current, int maximum)
        {
            if (current < lastHealth && current > 0)
                Emit(SoundCue.HitFlesh);
            lastHealth = current;
        }

        private void HandleDied()
        {
            if (deathPlayed) return;
            deathPlayed = true;
            // The body falls where it died: the death cry stays at that spot.
            if (Audible)
                AudioDirector.Instance.Play(Death, transform.position + Vector3.up * 1.2f, null);
        }

        private void Update()
        {
            if (IsDead || !Audible || Time.deltaTime <= 0f) return;
            NpcState state = brain.State;
            if (Time.time >= nextVocal)
            {
                bool hunting = state is NpcState.Chase or NpcState.Attack;
                if (state != NpcState.Attack)
                    Emit(hunting ? Chase : Idle, hunting ? 1f : 0.8f);
                nextVocal = Time.time + (hunting
                    ? listenerKind ? Random.Range(0.9f, 1.4f) : Random.Range(1.1f, 1.8f)
                    : Random.Range(5f, 10f));
            }

            float speed = agent && agent.enabled ? agent.velocity.magnitude : 0f;
            if (speed < 0.5f)
            {
                stepTimer = 0f;
                return;
            }
            stepTimer += Time.deltaTime;
            float interval = Mathf.Clamp((listenerKind ? 1.9f : 1.5f) / speed, 0.24f, 0.7f);
            if (stepTimer >= interval)
            {
                stepTimer = 0f;
                if (AudioDirector.Instance)
                    AudioDirector.Instance.Play(Step, transform.position, null, Mathf.Clamp01(0.5f + speed * 0.1f));
            }
        }
    }
}
