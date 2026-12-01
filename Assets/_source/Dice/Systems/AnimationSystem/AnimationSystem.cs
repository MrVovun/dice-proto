using UnityEngine;
using System.Collections;
using System.Collections.Generic;
using UnityEngine.Playables;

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
    }

    BB_AnimationState animationState;
    BB_GameEvents gameEvents;
    BB_GameState gameState;
    BB_CameraState cameraState;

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
    Coroutine delayedKillSoundCoroutine;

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
                if (opp && opp.runtimeAnimatorController != null)
                    TryPlayRequestedAnimation(opp, opponentLoseTrigger, false);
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

    void BeginOpponentDefeat(OpponentId opponent)
    {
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

    IEnumerator CoPlayJesterShotVfx(ParticleSystem[] particles)
    {
        float previousTime = 0f;
        for (int i = 0; i < jesterShotVfxTimes.Length; i++)
        {
            float cueTime = Mathf.Max(previousTime, jesterShotVfxTimes[i]);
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
        for (int i = 0; i < particles.Length; i++)
        {
            if (particles[i])
                particles[i].Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        }
    }

    ParticleSystem[] FindJesterShotParticles()
    {
        int index = (int)OpponentId.Jester;
        if (opponentVisuals == null || index < 0 || index >= opponentVisuals.Length || !opponentVisuals[index])
            return System.Array.Empty<ParticleSystem>();

        var transforms = opponentVisuals[index].GetComponentsInChildren<Transform>(true);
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

    void CreateAudioSources()
    {
        musicSource = CreateAudioSource("Music", 0f, true);
        ambienceSource = CreateAudioSource("Ambience", 0f, true);
        opponentIdleSource = CreateAudioSource("Opponent Idle", opponentSpatialBlend, true);
        opponentKillSource = CreateAudioSource("Opponent Kill", opponentSpatialBlend, false);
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
        if (opponentKillSource)
            opponentKillSource.Stop();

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

    void StopDelayedKillSound()
    {
        if (delayedKillSoundCoroutine == null)
            return;

        StopCoroutine(delayedKillSoundCoroutine);
        delayedKillSoundCoroutine = null;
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

        if (gameEvents != null)
        {
            using (gameEvents.Scope(this))
                gameEvents.playerDefeat.Invoke(this);
        }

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
        StopJesterShotVfx();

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

        if (opponentKillCamDirectors != null)
        {
            for (int i = 0; i < opponentKillCamDirectors.Length; i++)
                StopDirector(opponentKillCamDirectors[i], true);
        }

        activeKillCamDirector = null;
        RestoreTemporaryKillCamBindings();
        RestoreGameplayAvatars();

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
        ResetCinematicPlayback(false);
        RestoreAllCinematicProps();
    }
}
