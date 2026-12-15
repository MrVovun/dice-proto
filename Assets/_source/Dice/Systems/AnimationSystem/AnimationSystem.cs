using UnityEngine;
using System.Collections;
using System.Collections.Generic;
using UnityEngine.Playables;
using UnityEngine.Serialization;

/// Minimal animation system for the trailer beats
public class AnimationSystem : SystemBase<BB_Dummy>
{
    [System.Serializable]
    sealed class OpponentAudioSet
    {
        public OpponentId opponent;
        public AudioClip idleLoop = null;
        [Range(0f, 1f)] public float idleVolume = 0.65f;
        public AudioClip killSound = null;
        [Range(0f, 1f)] public float killVolume = 1f;
        [Tooltip("Seconds relative to the kill animation. Positive delays the sound; negative gives the sound a pre-roll before the animation starts.")]
        [Range(-5f, 5f)] public float killDelay = 0f;
        [Tooltip("Played when the shopkeeper Jester executes this opponent after the player wins.")]
        public AudioClip defeatSound = null;
        [Range(0f, 1f)] public float defeatVolume = 1f;
        [Tooltip("Seconds from the start of Jester's shooting animation, independent of when the victim begins falling.")]
        [Min(0f)] public float defeatDelay = 0f;
        [Tooltip("If enabled, opponent progression waits until the entire defeat clip has finished playing.")]
        public bool forceDefeatSoundToEnd = false;
    }

    BB_AnimationState animationState;
    BB_GameEvents gameEvents;
    BB_GameState gameState;
    BB_CameraState cameraState;
    BB_UIState uiState;

    [SerializeField] Animator[] opponentAnimators;
    [SerializeField] RuntimeAnimatorController[] opponentFallbackControllers;
    [SerializeField] string opponentWinTrigger = "EnemyWin";
    [SerializeField] string opponentLoseTrigger = "EnemyLose";
    [SerializeField] string defaultOpponentTrigger = "Idle";
    [SerializeField] string opponentThrowState = "Throw";
    [SerializeField] GameObject[] opponentVisuals;
    [SerializeField] GameObject shopkeeperJester;
    [SerializeField] PlayableDirector[] opponentKillCamDirectors;
    [SerializeField] float fallbackDefeatAnimationDuration = 3f;
    [SerializeField] float defeatAnimationExtraDelay = 0.1f;

    [Header("Shopkeeper Execution")]
    [SerializeField] Animator shopkeeperJesterAnimator;
    [SerializeField] string shopkeeperIdleState = "Idle";
    [SerializeField] string shopkeeperShootState = "Shoot";
    [SerializeField] GameObject shopkeeperWeapon;
    [SerializeField] GameObject shopkeeperBlackboard;
    [FormerlySerializedAs("shopkeeperShotVfxTime")]
    [SerializeField, Min(0f), Tooltip("Seconds after the shooting animation starts. At this moment the muzzle VFX fires and the victim begins falling.")]
    float shopkeeperShotTime = 1f;
    [SerializeField, Min(0f), Tooltip("Extra hold after the shooter and victim animations finish, before the body disappears and progression continues.")]
    float shopkeeperPostExecutionDelay = 0.25f;
    [SerializeField, Tooltip("Freeze Jester on a chosen frame of the shooting animation until the execution finishes.")]
    bool freezeShopkeeperDuringExecution = true;
    [SerializeField, Min(0f), Tooltip("Seconds from the start of Jester's shooting animation at which his current pose is frozen.")]
    float shopkeeperFreezeTime = 1.1f;

    [Header("Shopkeeper Execution Blood")]
    [SerializeField, Tooltip("Spawned on the victim at the same cue as Jester's muzzle flash and the victim's fall.")]
    GameObject shopkeeperBloodSplatPrefab;
    [SerializeField, Tooltip("Offset from the victim's upper chest, in that bone's local space.")]
    Vector3 shopkeeperBloodLocalOffset = Vector3.zero;
    [SerializeField, Tooltip("Additional local rotation applied after the victim bone rotation and the prefab's authored rotation.")]
    Vector3 shopkeeperBloodLocalEuler = Vector3.zero;
    [SerializeField, Min(0.01f)] float shopkeeperBloodScale = 1f;
    [SerializeField, Min(0.1f)] float shopkeeperBloodLifetime = 4f;
    [SerializeField, Tooltip("Render layer used by the spawned splatter so it follows the project's VFX camera/render path.")]
    string shopkeeperBloodVfxLayer = "vfx";

    [Header("Shopkeeper Execution Camera")]
    [SerializeField] bool useShopkeeperExecutionCamera = true;
    [SerializeField] Transform shopkeeperGunCameraPose;
    [SerializeField, Min(0f), Tooltip("Seconds spent transitioning from the gameplay camera to the gun pose.")]
    float shopkeeperGunCameraMoveDuration = 0.25f;
    [SerializeField, Min(0f), Tooltip("Seconds the camera remains focused on the gun after completing the transition, before returning to the table camera.")]
    float shopkeeperGunCameraFocusDuration = 1.5f;
    [SerializeField, Min(0f), Tooltip("Seconds spent transitioning from the gun camera back to its original gameplay position.")]
    float shopkeeperGunCameraReturnDuration = 0.25f;

    [Header("Jester Kill VFX")]
    [SerializeField] string jesterShotVfxObjectName = "HitDustExplosion";
    [SerializeField] float[] jesterShotVfxTimes = { 4f, 10.6667f };

    [Header("Audio - World")]
    [SerializeField] AudioClip musicLoop;
    [SerializeField, Range(0f, 1f)] float musicVolume = 0.45f;
    [SerializeField] AudioClip ambienceLoop;
    [SerializeField, Range(0f, 1f)] float ambienceVolume = 0.65f;

    [Header("Audio - Opponents")]
    [SerializeField, Range(0f, 1f)] float opponentSpatialBlend = 0.35f;
    [SerializeField] OpponentAudioSet[] opponentAudio =
    {
        new OpponentAudioSet { opponent = OpponentId.Employee },
        new OpponentAudioSet { opponent = OpponentId.Jester },
        new OpponentAudioSet { opponent = OpponentId.Whisperer },
        new OpponentAudioSet { opponent = OpponentId.SmokeEater }
    };

    Coroutine defeatSequenceCoroutine;
    Coroutine opponentExecutionCoroutine;
    Coroutine killPreRollCoroutine;
    Coroutine jesterShotVfxCoroutine;
    PlayableDirector activeKillCamDirector;
    readonly List<GameObject> temporaryActivatedKillCamBindings = new List<GameObject>();
    readonly HashSet<string> missingAnimationRequests = new HashSet<string>();
    readonly Dictionary<OpponentId, List<PropRendererState>> cinematicPropRenderers =
        new Dictionary<OpponentId, List<PropRendererState>>();
    readonly Dictionary<Animator, Avatar> gameplayAvatars = new Dictionary<Animator, Avatar>();
    AudioSource musicSource;
    AudioSource ambienceSource;
    AudioSource opponentIdleSource;
    AudioSource opponentKillSource;
    AudioSource opponentDefeatSource;
    Coroutine delayedKillSoundCoroutine;
    Coroutine delayedDefeatSoundCoroutine;
    Coroutine shopkeeperCameraCoroutine;
    Coroutine shopkeeperFreezeCoroutine;
    GameObject activeShopkeeperBloodSplat;
    float forcedDefeatSoundEndTime;
    bool isDestroying;

    sealed class PropRendererState
    {
        public Renderer renderer;
        public bool defaultEnabled;
    }

    protected override void Awake()
    {
        base.Awake();
        animationState = GetBlackboard(DiceBlackboards.AnimationState) as BB_AnimationState;
        gameEvents = GetBlackboard(DiceBlackboards.GameEvents) as BB_GameEvents;
        gameState = GetBlackboard(DiceBlackboards.GameState) as BB_GameState;
        cameraState = GetBlackboard(DiceBlackboards.CameraState) as BB_CameraState;
        uiState = GetBlackboard(DiceBlackboards.UIState) as BB_UIState;
        CreateAudioSources();
        StartWorldAudio();

        if (animationState != null)
        {
            animationState.currentOpponent.AddListenerAndUpdate(OnOpponentChanged);
            animationState.opponentAnimationRequest.AddListener(OnOpponentAnimationRequested);
        }

        if (gameState != null)
        {
            gameState.matchState.AddListener(OnMatchStateChanged);
        }

        if (gameEvents != null)
            gameEvents.rollDiceRequest.AddListener(OnRollDiceRequested);

        // Kill timelines are explicitly started on defeat. Never inherit playback
        // state from Play On Awake or from the previous run.
        ResetCinematicPlayback(true);
        PlayIdleForCurrentOpponent();
    }

    void OnOpponentChanged(OpponentId opponent)
    {
        ResetCinematicPlayback(true);

        if (opponentVisuals == null)
            return;

        for (int i = 0; i < opponentVisuals.Length; i++)
        {
            var go = opponentVisuals[i];
            if (!go)
                continue;

            int slotIndex = i; // OpponentId value maps directly to index (None = 0)
            bool activate = slotIndex == (int)opponent;
            go.SetActive(activate);
        }

        UpdateShopkeeperVisibility();
        PlayShopkeeperIdle();
        StopJesterShotVfx();
        HideCinematicProps(opponent);
        PlayOpponentIdle(opponent);
        PlayIdleForCurrentOpponent();
    }

    void OnOpponentAnimationRequested(string triggerName)
    {
        var anim = GetAnimatorForOpponent(animationState.currentOpponent.Value);
        if (!anim || anim.runtimeAnimatorController == null)
            return;

        if (string.IsNullOrWhiteSpace(triggerName))
            triggerName = defaultOpponentTrigger;

        TryPlayRequestedAnimation(anim, triggerName);
    }

    void OnRollDiceRequested(BB_GameEvents.RollDiceRequest request)
    {
        if (request == null || request.opponentDice == null || request.opponentDice.Count == 0)
            return;

        var animator = GetAnimatorForOpponent(animationState.currentOpponent.Value);
        if (!animator || !animator.gameObject.activeInHierarchy)
            return;

        TryPlayRequestedAnimation(animator, opponentThrowState, false);
    }

    void OnMatchStateChanged(MatchState state)
    {
        UpdateShopkeeperVisibility();

        if (state == MatchState.MatchStarted)
        {
            ResetCinematicPlayback(true);
            if (animationState != null)
            {
                HideCinematicProps(animationState.currentOpponent.Value);
                PlayOpponentIdle(animationState.currentOpponent.Value);
            }
            PlayShopkeeperIdle();
            PlayIdleForCurrentOpponent();
            return;
        }

        if (state != MatchState.MatchEnded || gameState == null)
            return;

        var result = gameState.lastMatchResult.Value;
        var currentOpponent = animationState != null ? animationState.currentOpponent.Value : OpponentId.None;
        Animator opp = GetAnimatorForOpponent(currentOpponent);
        switch (state)
        {
            case MatchState.MatchEnded when result == Result.Win:
                BeginOpponentExecution(currentOpponent, opp);
                break;
            case MatchState.MatchEnded when result == Result.Loss:
                float killPreRoll = PlayOpponentKillSound(currentOpponent);
                if (killPreRoll > 0f)
                    killPreRollCoroutine = StartCoroutine(CoBeginOpponentDefeat(currentOpponent, killPreRoll));
                else
                    BeginOpponentDefeat(currentOpponent);
                break;
        }
    }

    IEnumerator CoBeginOpponentDefeat(OpponentId opponent, float preRoll)
    {
        yield return new WaitForSecondsRealtime(preRoll);
        killPreRollCoroutine = null;

        if (gameState == null ||
            gameState.matchState.Value != MatchState.MatchEnded ||
            gameState.lastMatchResult.Value != Result.Loss)
            yield break;

        BeginOpponentDefeat(opponent);
    }

    void BeginOpponentExecution(OpponentId opponent, Animator victim)
    {
        SetGameplayHudHidden(true);

        if (opponentExecutionCoroutine != null)
            StopCoroutine(opponentExecutionCoroutine);

        if (opponentIdleSource)
            opponentIdleSource.Stop();
        forcedDefeatSoundEndTime = 0f;
        if (opponent != OpponentId.Jester)
            ScheduleOpponentDefeatSound(opponent);

        Animator shooter = null;
        if (opponent != OpponentId.Jester)
        {
            shooter = GetShopkeeperAnimator();
            if (shooter)
            {
                PrepareShopkeeperShotVfx();
                SetShopkeeperExecutionProps(true);
                TryPlayRequestedAnimation(shooter, shopkeeperShootState, false);
                StartShopkeeperPoseFreeze(shooter);
                StartShopkeeperShotVfx();
                StartShopkeeperExecutionCamera();
            }
        }

        GameObject victimVisual = GetOpponentVisual(opponent);
        opponentExecutionCoroutine = StartCoroutine(
            CoOpponentExecution(opponent, victim, shooter, victimVisual));
    }

    IEnumerator CoOpponentExecution(
        OpponentId opponent,
        Animator victim,
        Animator shooter,
        GameObject victimVisual)
    {
        // A non-Jester victim reacts at the actual shot cue rather than when
        // the shooter first begins raising the gun.
        float victimDelay = opponent != OpponentId.Jester && shooter
            ? Mathf.Max(0f, shopkeeperShotTime)
            : 0f;
        if (victimDelay > 0f)
            yield return new WaitForSecondsRealtime(victimDelay);

        if (opponent != OpponentId.Jester && shooter)
            SpawnShopkeeperBloodSplat(victim, victimVisual);

        bool victimPlayed = victim && victim.runtimeAnimatorController != null &&
                            TryPlayRequestedAnimation(victim, opponentLoseTrigger, false);

        // Animator state information is updated on the next frame after Play.
        yield return null;

        float duration = Mathf.Max(
            GetRemainingAnimationDuration(victimPlayed ? victim : null),
            GetRemainingAnimationDuration(shooter));
        if (duration <= 0f)
            duration = Mathf.Max(0.1f, fallbackDefeatAnimationDuration);

        yield return new WaitForSecondsRealtime(duration);
        if (shopkeeperPostExecutionDelay > 0f)
            yield return new WaitForSecondsRealtime(shopkeeperPostExecutionDelay);

        float forcedSoundWait = forcedDefeatSoundEndTime - Time.realtimeSinceStartup;
        if (forcedSoundWait > 0f)
            yield return new WaitForSecondsRealtime(forcedSoundWait);

        if (victimVisual)
            victimVisual.SetActive(false);

        StopShopkeeperExecutionCamera(true);
        StopShopkeeperPoseFreeze(true);
        StopJesterShotVfx();
        StopShopkeeperBloodSplat();
        SetShopkeeperExecutionProps(false);
        if (opponent != OpponentId.Jester)
            PlayShopkeeperIdle();

        opponentExecutionCoroutine = null;
        if (gameEvents != null)
        {
            using (gameEvents.Scope(this))
                gameEvents.opponentDefeatComplete.Invoke(this);
        }

        SetGameplayHudHidden(false);
    }

    void BeginOpponentDefeat(OpponentId opponent)
    {
        SetGameplayHudHidden(true);

        Animator opp = GetAnimatorForOpponent(opponent);
        RestoreCinematicProps(opponent);
        var killCamDirector = GetKillCamDirectorForOpponent(opponent);
        bool playedAnimatorFallback = false;

        if (killCamDirector != null)
        {
            PrepareAnimatorForCinematicPlayback(opp);
            SetKillCamForOpponent(opponent, killCamDirector);
            killCamDirector = PlayKillCam(killCamDirector);
            if (opponent == OpponentId.Jester && killCamDirector != null)
                StartJesterShotVfx();
        }
        else if (opponent == OpponentId.Employee)
        {
            // The Employee does not kill the player himself. The shopkeeper
            // Jester fires from beside the player's chair.
            var shooter = GetShopkeeperAnimator();
            if (shooter)
            {
                PrepareShopkeeperShotVfx();
                SetShopkeeperExecutionProps(true);
                playedAnimatorFallback = TryPlayRequestedAnimation(
                    shooter, shopkeeperShootState, false);
                StartShopkeeperPoseFreeze(shooter);
                StartShopkeeperShotVfx();
                opp = shooter;
            }
        }
        else if (opp && opp.runtimeAnimatorController != null)
        {
            // Prefer the shared contract when a future controller provides
            // it. The shipped one-state controllers fall back to their
            // default defeat clip only when no timeline exists.
            playedAnimatorFallback = TryPlayRequestedAnimation(opp, opponentWinTrigger, false);
            if (!playedAnimatorFallback)
                playedAnimatorFallback = PlayDefaultAnimation(opp);
        }

        StartDefeatSequence(playedAnimatorFallback ? opp : null, killCamDirector);
    }

    void StartJesterShotVfx()
    {
        StopJesterShotVfx();
        var particles = FindJesterShotParticles();
        if (particles.Length == 0 || jesterShotVfxTimes == null || jesterShotVfxTimes.Length == 0)
            return;

        jesterShotVfxCoroutine = StartCoroutine(CoPlayJesterShotVfx(particles));
    }

    void StartShopkeeperShotVfx()
    {
        StopJesterShotVfx();
        var particles = PrepareShopkeeperShotVfx();
        if (particles.Length == 0)
            return;

        jesterShotVfxCoroutine = StartCoroutine(
            CoPlayJesterShotVfx(particles, new[] { Mathf.Max(0f, shopkeeperShotTime) }));
    }

    ParticleSystem[] PrepareShopkeeperShotVfx()
    {
        var particles = FindShotParticles(shopkeeperJester);
        for (int i = 0; i < particles.Length; i++)
        {
            var particle = particles[i];
            if (!particle)
                continue;

            // The revolver is enabled at the start of the animation. Prevent
            // its muzzle particles from auto-playing or looping on OnEnable;
            // the timed shot cue below is their sole playback authority.
            var main = particle.main;
            main.playOnAwake = false;
            main.loop = false;
            particle.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        return particles;
    }

    IEnumerator CoPlayJesterShotVfx(ParticleSystem[] particles)
    {
        yield return CoPlayJesterShotVfx(particles, jesterShotVfxTimes);
    }

    IEnumerator CoPlayJesterShotVfx(ParticleSystem[] particles, float[] cueTimes)
    {
        float previousTime = 0f;
        for (int i = 0; i < cueTimes.Length; i++)
        {
            float cueTime = Mathf.Max(previousTime, cueTimes[i]);
            float wait = cueTime - previousTime;
            if (wait > 0f)
                yield return new WaitForSecondsRealtime(wait);

            for (int particleIndex = 0; particleIndex < particles.Length; particleIndex++)
            {
                var particle = particles[particleIndex];
                if (!particle)
                    continue;

                particle.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                particle.Play(false);
            }

            previousTime = cueTime;
        }

        jesterShotVfxCoroutine = null;
    }

    void StopJesterShotVfx()
    {
        if (jesterShotVfxCoroutine != null)
        {
            StopCoroutine(jesterShotVfxCoroutine);
            jesterShotVfxCoroutine = null;
        }

        var particles = FindJesterShotParticles();
        StopParticles(particles);
        StopParticles(FindShotParticles(shopkeeperJester));
    }

    void SpawnShopkeeperBloodSplat(Animator victim, GameObject victimVisual)
    {
        StopShopkeeperBloodSplat();
        if (!shopkeeperBloodSplatPrefab)
            return;

        Transform anchor = FindShopkeeperBloodAnchor(victim, victimVisual);
        if (!anchor)
            return;

        Vector3 position = anchor.TransformPoint(shopkeeperBloodLocalOffset);
        Quaternion rotation = anchor.rotation *
                              Quaternion.Euler(shopkeeperBloodLocalEuler) *
                              shopkeeperBloodSplatPrefab.transform.rotation;
        activeShopkeeperBloodSplat = Instantiate(shopkeeperBloodSplatPrefab, position, rotation);
        activeShopkeeperBloodSplat.transform.localScale =
            Vector3.Scale(shopkeeperBloodSplatPrefab.transform.localScale,
                Vector3.one * Mathf.Max(0.01f, shopkeeperBloodScale));

        int vfxLayer = LayerMask.NameToLayer(shopkeeperBloodVfxLayer);
        if (vfxLayer >= 0)
            SetLayerRecursively(activeShopkeeperBloodSplat.transform, vfxLayer);

        Destroy(activeShopkeeperBloodSplat, Mathf.Max(0.1f, shopkeeperBloodLifetime));
    }

    static Transform FindShopkeeperBloodAnchor(Animator victim, GameObject victimVisual)
    {
        if (victim && victim.isHuman)
        {
            Transform anchor = victim.GetBoneTransform(HumanBodyBones.UpperChest);
            if (!anchor)
                anchor = victim.GetBoneTransform(HumanBodyBones.Chest);
            if (!anchor)
                anchor = victim.GetBoneTransform(HumanBodyBones.Head);
            if (anchor)
                return anchor;
        }

        if (victim)
            return victim.transform;
        return victimVisual ? victimVisual.transform : null;
    }

    static void SetLayerRecursively(Transform root, int layer)
    {
        if (!root)
            return;

        root.gameObject.layer = layer;
        for (int i = 0; i < root.childCount; i++)
            SetLayerRecursively(root.GetChild(i), layer);
    }

    void StopShopkeeperBloodSplat()
    {
        if (activeShopkeeperBloodSplat)
            Destroy(activeShopkeeperBloodSplat);
        activeShopkeeperBloodSplat = null;
    }

    static void StopParticles(ParticleSystem[] particles)
    {
        for (int i = 0; i < particles.Length; i++)
        {
            if (particles[i])
                particles[i].Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        }
    }

    ParticleSystem[] FindJesterShotParticles()
    {
        return FindShotParticles(GetOpponentVisual(OpponentId.Jester));
    }

    ParticleSystem[] FindShotParticles(GameObject root)
    {
        if (!root)
            return System.Array.Empty<ParticleSystem>();

        var transforms = root.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < transforms.Length; i++)
        {
            var candidate = transforms[i];
            if (candidate && candidate.name == jesterShotVfxObjectName)
                return candidate.GetComponentsInChildren<ParticleSystem>(true);
        }

        return System.Array.Empty<ParticleSystem>();
    }

    void SetKillCamForOpponent(OpponentId opponent, PlayableDirector director)
    {
        if (cameraState == null)
            return;

        string directorName = director ? director.gameObject.name.ToLowerInvariant() : string.Empty;
        CameraState cam;
        if (directorName.Contains("whisperer"))
        {
            cam = CameraState.WhispererKillCam;
        }
        else if (directorName.Contains("joker") || directorName.Contains("jester"))
        {
            cam = CameraState.JesterKillCam;
        }
        else switch (opponent)
        {
            case OpponentId.Whisperer:
                cam = CameraState.WhispererKillCam;
                break;
            case OpponentId.Jester:
                cam = CameraState.JesterKillCam;
                break;
            default:
                cam = CameraState.LockedOnTable;
                break;
        }

        using (cameraState.Scope(this))
        {
            cameraState.cameraState.Value = cam;
        }
    }

    void UpdateShopkeeperVisibility()
    {
        if (!shopkeeperJester)
            return;

        bool showShopkeeper = animationState != null && animationState.currentOpponent.Value != OpponentId.Jester;
        shopkeeperJester.SetActive(showShopkeeper);
    }

    Animator GetShopkeeperAnimator()
    {
        if (!shopkeeperJester)
            return null;

        if (!shopkeeperJesterAnimator)
            shopkeeperJesterAnimator = shopkeeperJester.GetComponentInChildren<Animator>(true);
        if (!shopkeeperJesterAnimator)
            return null;

        var controller = Resources.Load<RuntimeAnimatorController>(
            "OpponentAnimation/ShopkeeperJester");
        if (controller != null && shopkeeperJesterAnimator.runtimeAnimatorController != controller)
            shopkeeperJesterAnimator.runtimeAnimatorController = controller;

        return shopkeeperJesterAnimator;
    }

    void PlayShopkeeperIdle()
    {
        var animator = GetShopkeeperAnimator();
        if (!animator || !animator.gameObject.activeInHierarchy)
            return;

        StopShopkeeperPoseFreeze(true);
        SetShopkeeperExecutionProps(false);
        TryPlayRequestedAnimation(animator, shopkeeperIdleState, false);
    }

    void StartShopkeeperPoseFreeze(Animator animator)
    {
        StopShopkeeperPoseFreeze(true);
        if (!freezeShopkeeperDuringExecution || !animator)
            return;

        shopkeeperFreezeCoroutine = StartCoroutine(
            CoFreezeShopkeeperPose(animator, Mathf.Max(0f, shopkeeperFreezeTime)));
    }

    IEnumerator CoFreezeShopkeeperPose(Animator animator, float delay)
    {
        if (delay > 0f)
            yield return new WaitForSecondsRealtime(delay);

        shopkeeperFreezeCoroutine = null;
        if (animator && animator.isActiveAndEnabled)
            animator.speed = 0f;
    }

    void StopShopkeeperPoseFreeze(bool restoreSpeed)
    {
        if (shopkeeperFreezeCoroutine != null)
        {
            StopCoroutine(shopkeeperFreezeCoroutine);
            shopkeeperFreezeCoroutine = null;
        }

        if (restoreSpeed && shopkeeperJesterAnimator)
            shopkeeperJesterAnimator.speed = 1f;
    }

    void SetShopkeeperExecutionProps(bool executing)
    {
        if (shopkeeperWeapon)
            shopkeeperWeapon.SetActive(executing);
        if (shopkeeperBlackboard)
            shopkeeperBlackboard.SetActive(!executing);
    }

    void StartShopkeeperExecutionCamera()
    {
        StopShopkeeperExecutionCamera(false);
        if (!useShopkeeperExecutionCamera || cameraState == null || !shopkeeperGunCameraPose)
            return;

        using (cameraState.Scope(this))
            cameraState.cameraState.Value = CameraState.ControlledByCutscene;

        shopkeeperCameraCoroutine = StartCoroutine(CoShopkeeperExecutionCamera());
    }

    IEnumerator CoShopkeeperExecutionCamera()
    {
        // Allow state-bound gameplay cameras to deactivate first.
        yield return null;

        var outputCamera = Camera.main;
        if (!outputCamera)
        {
            shopkeeperCameraCoroutine = null;
            yield break;
        }

        Transform cameraTransform = outputCamera.transform;
        Vector3 gameplayPosition = cameraTransform.position;
        Quaternion gameplayRotation = cameraTransform.rotation;

        yield return MoveCameraToPose(
            cameraTransform, shopkeeperGunCameraPose, shopkeeperGunCameraMoveDuration);

        float focusElapsed = 0f;
        while (focusElapsed < shopkeeperGunCameraFocusDuration)
        {
            ApplyCameraPose(cameraTransform, shopkeeperGunCameraPose);
            focusElapsed += Time.unscaledDeltaTime;
            yield return null;
        }

        yield return MoveCameraToPose(
            cameraTransform,
            gameplayPosition,
            gameplayRotation,
            shopkeeperGunCameraReturnDuration);

        shopkeeperCameraCoroutine = null;
        RestoreDefaultGameplayCamera();
    }

    static IEnumerator MoveCameraToPose(Transform cameraTransform, Transform target, float duration)
    {
        if (!cameraTransform || !target)
            yield break;

        yield return MoveCameraToPose(
            cameraTransform, target.position, target.rotation, duration);
    }

    static IEnumerator MoveCameraToPose(
        Transform cameraTransform,
        Vector3 targetPosition,
        Quaternion targetRotation,
        float duration)
    {
        if (!cameraTransform)
            yield break;

        Vector3 startPosition = cameraTransform.position;
        Quaternion startRotation = cameraTransform.rotation;
        if (duration <= 0f)
        {
            cameraTransform.SetPositionAndRotation(targetPosition, targetRotation);
            yield break;
        }

        float elapsed = 0f;
        while (elapsed < duration && cameraTransform)
        {
            elapsed += Time.unscaledDeltaTime;
            float linear = Mathf.Clamp01(elapsed / duration);
            float eased = linear * linear * (3f - 2f * linear);
            cameraTransform.position = Vector3.Lerp(startPosition, targetPosition, eased);
            cameraTransform.rotation = Quaternion.Slerp(startRotation, targetRotation, eased);
            yield return null;
        }

        if (cameraTransform)
            cameraTransform.SetPositionAndRotation(targetPosition, targetRotation);
    }

    static void ApplyCameraPose(Transform cameraTransform, Transform pose)
    {
        if (!cameraTransform || !pose)
            return;

        cameraTransform.SetPositionAndRotation(pose.position, pose.rotation);
    }

    void StopShopkeeperExecutionCamera(bool restoreDefault)
    {
        if (shopkeeperCameraCoroutine != null)
        {
            StopCoroutine(shopkeeperCameraCoroutine);
            shopkeeperCameraCoroutine = null;
        }

        if (restoreDefault)
            RestoreDefaultGameplayCamera();
    }

    void RestoreDefaultGameplayCamera()
    {
        if (isDestroying || cameraState == null)
            return;

        using (cameraState.Scope(this))
            cameraState.cameraState.Value = CameraState.LockedOnTable;
    }

    void SetGameplayHudHidden(bool hidden)
    {
        if (isDestroying || uiState == null || uiState.gameplayHudHidden.Value == hidden)
            return;

        using (uiState.Scope(this))
            uiState.gameplayHudHidden.Value = hidden;
    }

    GameObject GetOpponentVisual(OpponentId opponent)
    {
        int index = (int)opponent;
        if (opponentVisuals == null || index < 0 || index >= opponentVisuals.Length)
            return null;

        return opponentVisuals[index];
    }

    void CreateAudioSources()
    {
        musicSource = CreateAudioSource("Music", 0f, true);
        ambienceSource = CreateAudioSource("Ambience", 0f, true);
        opponentIdleSource = CreateAudioSource("Opponent Idle", opponentSpatialBlend, true);
        opponentKillSource = CreateAudioSource("Opponent Kill", opponentSpatialBlend, false);
        opponentDefeatSource = CreateAudioSource("Opponent Defeat", opponentSpatialBlend, false);
    }

    AudioSource CreateAudioSource(string sourceName, float spatialBlend, bool loop)
    {
        var audioObject = new GameObject(sourceName);
        audioObject.transform.SetParent(transform, false);
        var source = audioObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.loop = loop;
        source.spatialBlend = spatialBlend;
        return source;
    }

    void StartWorldAudio()
    {
        PlayLoop(musicSource, musicLoop, musicVolume);
        PlayLoop(ambienceSource, ambienceLoop, ambienceVolume);
    }

    static void PlayLoop(AudioSource source, AudioClip clip, float volume)
    {
        if (!source)
            return;

        source.Stop();
        source.clip = clip;
        source.volume = volume;
        if (clip)
            source.Play();
    }

    void PlayOpponentIdle(OpponentId opponent)
    {
        StopDelayedKillSound();
        StopDelayedDefeatSound();
        if (opponentKillSource)
            opponentKillSource.Stop();
        if (opponentDefeatSource)
            opponentDefeatSource.Stop();

        var audio = GetOpponentAudio(opponent);
        if (audio == null)
        {
            PlayLoop(opponentIdleSource, null, 0f);
            return;
        }

        PositionOpponentAudio(opponentIdleSource, opponent);
        PlayLoop(opponentIdleSource, audio.idleLoop, audio.idleVolume);
    }

    float PlayOpponentKillSound(OpponentId opponent)
    {
        if (opponentIdleSource)
            opponentIdleSource.Stop();

        StopDelayedKillSound();
        var audio = GetOpponentAudio(opponent);
        if (audio == null || !audio.killSound || !opponentKillSource)
            return 0f;

        PositionOpponentAudio(opponentKillSource, opponent);
        if (audio.killDelay > 0f)
        {
            delayedKillSoundCoroutine = StartCoroutine(CoPlayKillSound(
                audio.killSound, audio.killVolume, audio.killDelay));
            return 0f;
        }

        opponentKillSource.PlayOneShot(audio.killSound, audio.killVolume);
        return Mathf.Max(0f, -audio.killDelay);
    }

    IEnumerator CoPlayKillSound(AudioClip clip, float volume, float delay)
    {
        yield return new WaitForSecondsRealtime(delay);
        delayedKillSoundCoroutine = null;
        if (opponentKillSource && clip)
            opponentKillSource.PlayOneShot(clip, volume);
    }

    void ScheduleOpponentDefeatSound(OpponentId opponent)
    {
        StopDelayedDefeatSound();
        if (opponentDefeatSource)
            opponentDefeatSource.Stop();

        var audio = GetOpponentAudio(opponent);
        if (audio == null || !audio.defeatSound || !opponentDefeatSource)
            return;

        PositionOpponentAudio(opponentDefeatSource, opponent);
        // Defeat audio is authored against the shooter performance, not the
        // delayed victim reaction. Zero means the first frame of Jester's clip.
        float delayFromExecutionStart = Mathf.Max(0f, audio.defeatDelay);
        if (audio.forceDefeatSoundToEnd)
        {
            forcedDefeatSoundEndTime = Time.realtimeSinceStartup +
                                        delayFromExecutionStart +
                                        Mathf.Max(0f, audio.defeatSound.length);
        }
        if (delayFromExecutionStart <= 0f)
        {
            opponentDefeatSource.PlayOneShot(audio.defeatSound, audio.defeatVolume);
            return;
        }

        delayedDefeatSoundCoroutine = StartCoroutine(CoPlayDefeatSound(
            audio.defeatSound, audio.defeatVolume, delayFromExecutionStart));
    }

    IEnumerator CoPlayDefeatSound(AudioClip clip, float volume, float delay)
    {
        yield return new WaitForSecondsRealtime(delay);
        delayedDefeatSoundCoroutine = null;
        if (opponentDefeatSource && clip)
            opponentDefeatSource.PlayOneShot(clip, volume);
    }

    void StopDelayedKillSound()
    {
        if (delayedKillSoundCoroutine == null)
            return;

        StopCoroutine(delayedKillSoundCoroutine);
        delayedKillSoundCoroutine = null;
    }

    void StopDelayedDefeatSound()
    {
        if (delayedDefeatSoundCoroutine == null)
            return;

        StopCoroutine(delayedDefeatSoundCoroutine);
        delayedDefeatSoundCoroutine = null;
    }

    OpponentAudioSet GetOpponentAudio(OpponentId opponent)
    {
        if (opponentAudio == null)
            return null;

        for (int i = 0; i < opponentAudio.Length; i++)
        {
            if (opponentAudio[i] != null && opponentAudio[i].opponent == opponent)
                return opponentAudio[i];
        }

        return null;
    }

    void PositionOpponentAudio(AudioSource source, OpponentId opponent)
    {
        if (!source)
            return;

        int index = (int)opponent;
        if (opponentVisuals != null && index >= 0 && index < opponentVisuals.Length && opponentVisuals[index])
            source.transform.position = opponentVisuals[index].transform.position;
    }

    void HideCinematicProps(OpponentId opponent)
    {
        var propRenderers = GetCinematicPropRenderers(opponent);
        for (int i = 0; i < propRenderers.Count; i++)
        {
            var state = propRenderers[i];
            if (state.renderer)
                state.renderer.enabled = false;
        }
    }

    void RestoreCinematicProps(OpponentId opponent)
    {
        if (!cinematicPropRenderers.TryGetValue(opponent, out var propRenderers))
            return;

        for (int i = 0; i < propRenderers.Count; i++)
        {
            var state = propRenderers[i];
            if (state.renderer)
                state.renderer.enabled = state.defaultEnabled;
        }
    }

    void RestoreAllCinematicProps()
    {
        foreach (var pair in cinematicPropRenderers)
            RestoreCinematicProps(pair.Key);
    }

    List<PropRendererState> GetCinematicPropRenderers(OpponentId opponent)
    {
        if (cinematicPropRenderers.TryGetValue(opponent, out var cached))
            return cached;

        var result = new List<PropRendererState>();
        cinematicPropRenderers.Add(opponent, result);

        int index = (int)opponent;
        if (opponentVisuals == null || index < 0 || index >= opponentVisuals.Length || !opponentVisuals[index])
            return result;

        var renderers = opponentVisuals[index].GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            var renderer = renderers[i];
            if (!renderer || !IsCinematicProp(renderer, opponent))
                continue;

            result.Add(new PropRendererState
            {
                renderer = renderer,
                defaultEnabled = renderer.enabled
            });
        }

        return result;
    }

    static bool IsCinematicProp(Renderer renderer, OpponentId opponent)
    {
        string objectName = renderer.gameObject.name.ToLowerInvariant();
        string meshName = GetRendererMeshName(renderer);

        switch (opponent)
        {
            case OpponentId.Whisperer:
                return objectName.Contains("dagger") || meshName.Contains("dagger");
            case OpponentId.Jester:
                return objectName.Contains("revolver") || objectName.Contains("pistol") ||
                       meshName.Contains("revolver") || meshName.Contains("pistol");
            default:
                return false;
        }
    }

    static string GetRendererMeshName(Renderer renderer)
    {
        if (renderer is SkinnedMeshRenderer skinned && skinned.sharedMesh)
            return skinned.sharedMesh.name.ToLowerInvariant();

        var meshFilter = renderer.GetComponent<MeshFilter>();
        return meshFilter && meshFilter.sharedMesh
            ? meshFilter.sharedMesh.name.ToLowerInvariant()
            : string.Empty;
    }

    Animator GetAnimatorForOpponent(OpponentId opponent)
    {
        int index = (int)opponent;
        if (index < 0)
            return null;

        if (opponentAnimators != null && index < opponentAnimators.Length && opponentAnimators[index] == null)
        {
            if (opponentVisuals != null && index < opponentVisuals.Length && opponentVisuals[index] != null)
                opponentAnimators[index] = opponentVisuals[index].GetComponentInChildren<Animator>(true);
        }

        if (opponentAnimators == null || index >= opponentAnimators.Length)
            return null;

        var animator = opponentAnimators[index];
        if (!animator)
            return null;

        if (!gameplayAvatars.ContainsKey(animator))
            gameplayAvatars.Add(animator, animator.avatar);

        // Generated controllers live in Resources so imported clips can be
        // wired without fragile scene references to FBX sub-assets.
        var gameplayController = Resources.Load<RuntimeAnimatorController>(
            $"OpponentAnimation/{opponent}");
        if (gameplayController != null && animator.runtimeAnimatorController != gameplayController)
            animator.runtimeAnimatorController = gameplayController;

        if (animator.runtimeAnimatorController == null &&
            opponentFallbackControllers != null &&
            index < opponentFallbackControllers.Length &&
            opponentFallbackControllers[index] != null)
        {
            animator.runtimeAnimatorController = opponentFallbackControllers[index];
        }

        return animator;
    }

    bool TryPlayRequestedAnimation(Animator animator, string requestedStateOrTrigger, bool warnIfMissing = true)
    {
        if (!animator || animator.runtimeAnimatorController == null)
            return false;

        if (!string.IsNullOrEmpty(requestedStateOrTrigger) && HasTriggerParameter(animator, requestedStateOrTrigger))
        {
            PrepareAnimatorForPlayback(animator);
            animator.ResetTrigger(requestedStateOrTrigger);
            animator.SetTrigger(requestedStateOrTrigger);
            return true;
        }

        if (!string.IsNullOrEmpty(requestedStateOrTrigger))
        {
            int stateHash = Animator.StringToHash(requestedStateOrTrigger);
            int fullPathHash = Animator.StringToHash($"Base Layer.{requestedStateOrTrigger}");
            if (!animator.HasState(0, stateHash) && animator.HasState(0, fullPathHash))
                stateHash = fullPathHash;

            if (animator.HasState(0, stateHash))
            {
                PrepareAnimatorForPlayback(animator);
                animator.Play(stateHash, 0, 0f);
                return true;
            }
        }

        string requestKey = $"{animator.runtimeAnimatorController.name}:{requestedStateOrTrigger}";
        if (warnIfMissing && missingAnimationRequests.Add(requestKey))
        {
            Debug.LogWarning(
                $"Animation request '{requestedStateOrTrigger}' is not defined by controller " +
                $"'{animator.runtimeAnimatorController.name}'. The current pose was preserved instead of restarting state 0.",
                animator);
        }

        return false;
    }

    static void PrepareAnimatorForPlayback(Animator animator)
    {
        if (!animator)
            return;

        animator.speed = 1f;
        animator.enabled = true;
    }

    void PrepareAnimatorForCinematicPlayback(Animator animator)
    {
        if (!animator)
            return;

        if (!gameplayAvatars.ContainsKey(animator))
            gameplayAvatars.Add(animator, animator.avatar);

        // The original kill timelines contain Generic transform animation.
        // Gameplay uses a Humanoid avatar for the imported sitting/throwing
        // clips, so temporarily remove that avatar before Timeline evaluates
        // the cinematic. Otherwise Unity remaps the Generic root as Humanoid
        // motion and rotates/translates the character into the table.
        animator.avatar = null;
        animator.Rebind();
        PrepareAnimatorForPlayback(animator);
    }

    void RestoreGameplayAvatars()
    {
        foreach (var pair in gameplayAvatars)
        {
            var animator = pair.Key;
            if (!animator || animator.avatar == pair.Value)
                continue;

            animator.avatar = pair.Value;
            animator.Rebind();
            if (animator.isActiveAndEnabled)
                animator.Update(0f);
        }
    }

    static bool PlayDefaultAnimation(Animator animator)
    {
        if (!animator || animator.runtimeAnimatorController == null)
            return false;

        PrepareAnimatorForPlayback(animator);
        animator.Rebind();
        animator.Update(0f);
        return true;
    }

    void PlayIdleForCurrentOpponent()
    {
        if (animationState == null)
            return;

        var animator = GetAnimatorForOpponent(animationState.currentOpponent.Value);
        if (!animator || !animator.gameObject.activeInHierarchy)
            return;

        // Existing cinematic-only controllers have no Idle state and remain
        // frozen at frame zero. Future Mixamo/Animator controllers can opt in
        // simply by exposing an Idle state or trigger.
        TryPlayRequestedAnimation(animator, defaultOpponentTrigger, false);
    }

    static bool HasTriggerParameter(Animator animator, string parameterName)
    {
        if (animator == null || string.IsNullOrEmpty(parameterName))
            return false;

        var parameters = animator.parameters;
        for (int i = 0; i < parameters.Length; i++)
        {
            if (parameters[i].type == AnimatorControllerParameterType.Trigger && parameters[i].name == parameterName)
                return true;
        }

        return false;
    }

    void StartDefeatSequence(Animator opp, PlayableDirector killCamDirector)
    {
        if (defeatSequenceCoroutine != null)
            StopCoroutine(defeatSequenceCoroutine);
        defeatSequenceCoroutine = StartCoroutine(CoDefeatSequence(opp, killCamDirector));
    }

    IEnumerator CoDefeatSequence(Animator opp, PlayableDirector killCamDirector)
    {
        if (killCamDirector != null)
        {
            // PlayableDirector is the authority for cinematic timing. Polling its
            // actual state avoids guessing from a looping Animator state.
            yield return null;

            float elapsed = 0f;
            float timeout = IsFinitePositive(killCamDirector.duration)
                ? Mathf.Clamp((float)killCamDirector.duration + 2f, 1f, 60f)
                : Mathf.Clamp(fallbackDefeatAnimationDuration + 2f, 1f, 60f);

            while (killCamDirector &&
                   killCamDirector.state == PlayState.Playing &&
                   elapsed < timeout)
            {
                elapsed += Time.unscaledDeltaTime;
                yield return null;
            }

            if (killCamDirector && killCamDirector.state == PlayState.Playing)
                killCamDirector.Stop();
        }
        else
        {
            float waitDuration = GetRemainingAnimationDuration(opp);
            if (waitDuration <= 0f)
                waitDuration = Mathf.Max(0.1f, fallbackDefeatAnimationDuration);

            yield return new WaitForSecondsRealtime(waitDuration);
        }

        if (defeatAnimationExtraDelay > 0f)
            yield return new WaitForSecondsRealtime(defeatAnimationExtraDelay);

        RestoreTemporaryKillCamBindings();
        activeKillCamDirector = null;
        defeatSequenceCoroutine = null;
        StopShopkeeperPoseFreeze(true);
        SetShopkeeperExecutionProps(false);

        if (gameEvents != null)
        {
            using (gameEvents.Scope(this))
                gameEvents.playerDefeat.Invoke(this);
        }

        SetGameplayHudHidden(false);

    }

    static bool IsFinitePositive(double value)
    {
        return value > 0d && !double.IsNaN(value) && !double.IsInfinity(value);
    }

    float GetRemainingAnimationDuration(Animator animator)
    {
        if (!animator || animator.runtimeAnimatorController == null)
            return 0f;

        var state = animator.GetCurrentAnimatorStateInfo(0);
        if (state.length <= 0f || float.IsNaN(state.length) || float.IsInfinity(state.length))
            return 0f;

        float normalized = Mathf.Clamp01(state.normalizedTime);
        return Mathf.Clamp((1f - normalized) * state.length, 0.1f, 30f);
    }

    PlayableDirector PlayKillCam(PlayableDirector director)
    {
        if (!director || director.playableAsset == null)
            return null;

        if (activeKillCamDirector && activeKillCamDirector != director)
            StopDirector(activeKillCamDirector, true);

        ActivateDirectorBindings(director);
        director.Stop();
        director.time = 0d;
        director.Evaluate();
        director.Play();
        activeKillCamDirector = director;
        return director;
    }

    PlayableDirector GetKillCamDirectorForOpponent(OpponentId opponent)
    {
        int index = (int)opponent;
        if (index < 0)
            return null;

        if (opponentKillCamDirectors != null && index < opponentKillCamDirectors.Length)
        {
            var assignedDirector = opponentKillCamDirectors[index];
            if (assignedDirector)
                return assignedDirector;
        }

        var discoveredDirector = FindKillCamDirectorForOpponent(opponent);
        if (discoveredDirector &&
            opponentKillCamDirectors != null &&
            index < opponentKillCamDirectors.Length)
        {
            opponentKillCamDirectors[index] = discoveredDirector;
        }

        return discoveredDirector;
    }

    PlayableDirector FindKillCamDirectorForOpponent(OpponentId opponent)
    {
        string opponentName = opponent.ToString().ToLowerInvariant();
        bool isJester = opponent == OpponentId.Jester;
        var directors = FindObjectsByType<PlayableDirector>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < directors.Length; i++)
        {
            var director = directors[i];
            if (!director)
                continue;

            string objectName = director.gameObject.name.ToLowerInvariant();
            if (objectName.Contains(opponentName) || (isJester && objectName.Contains("joker")))
                return director;
        }

        return null;
    }

    void ActivateDirectorBindings(PlayableDirector director)
    {
        RestoreTemporaryKillCamBindings();

        var playableAsset = director.playableAsset;
        if (playableAsset == null)
            return;

        foreach (var output in playableAsset.outputs)
        {
            var bound = director.GetGenericBinding(output.sourceObject);
            GameObject go = null;
            if (bound is Component component)
                go = component.gameObject;
            else if (bound is GameObject gameObject)
                go = gameObject;

            if (!go || go.activeSelf)
                continue;

            go.SetActive(true);
            temporaryActivatedKillCamBindings.Add(go);
        }
    }

    void RestoreTemporaryKillCamBindings()
    {
        for (int i = 0; i < temporaryActivatedKillCamBindings.Count; i++)
        {
            var go = temporaryActivatedKillCamBindings[i];
            if (go)
                go.SetActive(false);
        }

        temporaryActivatedKillCamBindings.Clear();
    }

    void ResetCinematicPlayback(bool resetAnimators)
    {
        StopShopkeeperExecutionCamera(true);
        StopShopkeeperPoseFreeze(true);
        StopJesterShotVfx();
        StopShopkeeperBloodSplat();
        forcedDefeatSoundEndTime = 0f;

        if (killPreRollCoroutine != null)
        {
            StopCoroutine(killPreRollCoroutine);
            killPreRollCoroutine = null;
        }

        if (defeatSequenceCoroutine != null)
        {
            StopCoroutine(defeatSequenceCoroutine);
            defeatSequenceCoroutine = null;
        }

        if (opponentExecutionCoroutine != null)
        {
            StopCoroutine(opponentExecutionCoroutine);
            opponentExecutionCoroutine = null;
        }

        if (opponentKillCamDirectors != null)
        {
            for (int i = 0; i < opponentKillCamDirectors.Length; i++)
                StopDirector(opponentKillCamDirectors[i], true);
        }

        activeKillCamDirector = null;
        RestoreTemporaryKillCamBindings();
        RestoreGameplayAvatars();
        SetShopkeeperExecutionProps(false);
        SetGameplayHudHidden(false);

        if (!resetAnimators || opponentAnimators == null)
            return;

        for (int i = 0; i < opponentAnimators.Length; i++)
        {
            var animator = opponentAnimators[i];
            if (!animator)
                continue;

            animator.Rebind();
            if (animator.isActiveAndEnabled)
                animator.Update(0f);
            animator.speed = 0f;
        }
    }

    static void StopDirector(PlayableDirector director, bool rewind)
    {
        if (!director)
            return;

        director.Stop();
        if (rewind)
            director.time = 0d;
    }

    void OnDestroy()
    {
        isDestroying = true;

        if (animationState != null)
        {
            animationState.currentOpponent.RemoveListener(OnOpponentChanged);
            animationState.opponentAnimationRequest.RemoveListener(OnOpponentAnimationRequested);
        }

        if (gameState != null)
            gameState.matchState.RemoveListener(OnMatchStateChanged);

        if (gameEvents != null)
            gameEvents.rollDiceRequest.RemoveListener(OnRollDiceRequested);

        StopDelayedKillSound();
        StopDelayedDefeatSound();
        ResetCinematicPlayback(false);
        RestoreAllCinematicProps();
    }
}
