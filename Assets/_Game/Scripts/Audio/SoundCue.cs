namespace TheLastSignal.Audio
{
    /// <summary>
    /// Every playable sound effect. Music and ambience beds use <see cref="MusicTrack"/>. Append at the end: the number seeds
    /// the synthesis, and <see cref="RecordedSounds"/> stores it.
    /// </summary>
    public enum SoundCue
    {
        Gunshot,
        DryFire,
        Hitmarker,
        HitFlesh,
        PlayerHurt,
        PlayerDeath,
        StepWalk,
        StepRun,
        Jump,
        Land,
        RunnerIdle,
        RunnerDetect,
        RunnerChase,
        RunnerAttack,
        RunnerDeath,
        RunnerStep,
        ListenerIdle,
        ListenerDetect,
        ListenerChase,
        ListenerAttack,
        ListenerDeath,
        ListenerStep,
        BottleThrow,
        BottleBreak,
        PickupItem,
        PickupAmmo,
        PickupKit,
        PickupWeapon,
        KitUse,
        DoorOpen,
        SwitchClunk,
        GeneratorStart,
        GeneratorHum,
        Alarm,
        Radio,
        ChapterSting,
        Transition,
        Reload,
        RunnerInvestigate,
        ListenerInvestigate,
        AxeSwing,
        WireConnect,
        WireReject,
        RunnerHurt,
        RunnerBreath,
        ListenerHurt,
        ListenerRattle,
        AxeHit,
        AxeBlocked,
        BulletImpact,
        PlayerBreath,
        PlayerRecover,
        PhasesLive,
        RadioStatic,
        RadioCarrier,
        RadioDial,
        RadioLock,
        ListenerNotice,
        MorganStepWalk,
        MorganStepRun,
        MorganStepSprint,
        MorganStepCrouch,
        MorganStepGrassWalk,
        MorganStepGrassRun,
        MorganStepDirtWalk,
        MorganStepDirtRun,
        MorganStepMetalWalk,
        MorganStepMetalRun
    }

    public enum MusicTrack
    {
        Menu,
        MenuAmbience,
        ForgottenCityCalm,
        ForgottenCityTension,
        ForgottenCityAmbience,
        SilentHospitalCalm,
        SilentHospitalTension,
        SilentHospitalAmbience,
        AwakeningCalm,
        AwakeningTension,
        AwakeningAmbience,
        LastSignalCalm,
        LastSignalTension,
        LastSignalAmbience,
        Victory,
        Defeat
    }

    /// <summary>Playback rules for one cue: mix level, variation, 3D range and voice limits.</summary>
    public readonly struct CueSpec
    {
        public readonly int Variants;
        public readonly float Volume;
        public readonly float PitchJitter;
        /// <summary>True: positioned 3D sound with custom roll-off. False: 2D (player's own sounds, interface).</summary>
        public readonly bool Spatial;
        public readonly float MaxDistance;
        /// <summary>Simultaneous instances allowed; the oldest is replaced when <see cref="Steal"/>, else the new one is dropped.</summary>
        public readonly int MaxInstances;
        public readonly bool Steal;
        /// <summary>Minimum real seconds between two starts of this cue.</summary>
        public readonly float Cooldown;
        /// <summary>Higher wins when the voice pool is full.</summary>
        public readonly int Priority;
        public readonly bool Loop;
        /// <summary>Routes to the Music group (stingers) instead of SFX.</summary>
        public readonly bool Music;

        public CueSpec(int variants, float volume, float pitchJitter, bool spatial, float maxDistance, int maxInstances,
            bool steal, float cooldown, int priority, bool loop = false, bool music = false)
        {
            Variants = variants;
            Volume = volume;
            PitchJitter = pitchJitter;
            Spatial = spatial;
            MaxDistance = maxDistance;
            MaxInstances = maxInstances;
            Steal = steal;
            Cooldown = cooldown;
            Priority = priority;
            Loop = loop;
            Music = music;
        }
    }
}
