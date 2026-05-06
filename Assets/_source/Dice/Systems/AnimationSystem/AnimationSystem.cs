using UnityEngine;
using System.Collections;
using System.Collections.Generic;
using UnityEngine.Playables;

/// Minimal animation system for the trailer beats
public class AnimationSystem : SystemBase<BB_Dummy>
{
    BB_AnimationState animationState;
    BB_GameEvents gameEvents;
    BB_GameState gameState;
    BB_CameraState cameraState;

    [SerializeField] Animator[] opponentAnimators;
    [SerializeField] RuntimeAnimatorController[] opponentFallbackControllers;
    [SerializeField] string opponentWinTrigger = "EnemyWin";
    [SerializeField] string opponentLoseTrigger = "EnemyLose";
    [SerializeField] string defaultOpponentTrigger = "Idle";
    [SerializeField] GameObject[] opponentVisuals;
    [SerializeField] GameObject shopkeeperJester; 
    [SerializeField] PlayableDirector[] opponentKillCamDirectors;
    [SerializeField] float fallbackDefeatAnimationDuration = 3f;
    [SerializeField] float defeatAnimationExtraDelay = 0.1f;

    Coroutine defeatSequenceCoroutine;
    readonly List<GameObject> temporaryActivatedKillCamBindings = new List<GameObject>();

    protected override void Awake()
    {
        base.Awake();
        animationState = GetBlackboard(DiceBlackboards.AnimationState) as BB_AnimationState;
        gameEvents = GetBlackboard(DiceBlackboards.GameEvents) as BB_GameEvents;
        gameState = GetBlackboard(DiceBlackboards.GameState) as BB_GameState;
        cameraState = GetBlackboard(DiceBlackboards.CameraState) as BB_CameraState;

        if (animationState != null)
        {
            animationState.currentOpponent.AddListenerAndUpdate(OnOpponentChanged);
            animationState.opponentAnimationRequest.AddListener(OnOpponentAnimationRequested);
        }

        if (gameState != null)
        {
            gameState.matchState.AddListener(OnMatchStateChanged);
        }
    }

    void OnOpponentChanged(OpponentId opponent)
    {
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
    }

    void OnOpponentAnimationRequested(string triggerName)
    {
        var anim = GetAnimatorForOpponent(animationState.currentOpponent.Value);
        if (!anim || anim.runtimeAnimatorController == null)
            return;

        if (string.IsNullOrWhiteSpace(triggerName))
            triggerName = defaultOpponentTrigger;

        TriggerOrPlay(anim, triggerName);

        SetKillCamForOpponent(animationState.currentOpponent.Value);
    }

    void OnMatchStateChanged(MatchState state)
    {
        UpdateShopkeeperVisibility();

        if (state != MatchState.MatchEnded || gameState == null)
            return;

        var result = gameState.lastMatchResult.Value;
        var currentOpponent = animationState != null ? animationState.currentOpponent.Value : OpponentId.None;
        Animator opp = GetAnimatorForOpponent(currentOpponent);
        switch (state)
        {
            case MatchState.MatchEnded when result == Result.Win:
                if (opp && opp.runtimeAnimatorController != null)
                    TriggerOrPlay(opp, opponentLoseTrigger);
                break;
            case MatchState.MatchEnded when result == Result.Loss:
                if (opp && opp.runtimeAnimatorController != null)
                    TriggerOrPlay(opp, opponentWinTrigger);
                SetKillCamForOpponent(currentOpponent);
                var killCamDirector = PlayKillCamForOpponent(currentOpponent);
                StartDefeatSequence(opp, killCamDirector);
                break;
        }
    }

    void SetKillCamForOpponent(OpponentId opponent)
    {
        if (cameraState == null)
            return;

        CameraState cam;
        switch (opponent)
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

        if (animator.runtimeAnimatorController == null &&
            opponentFallbackControllers != null &&
            index < opponentFallbackControllers.Length &&
            opponentFallbackControllers[index] != null)
        {
            animator.runtimeAnimatorController = opponentFallbackControllers[index];
        }

        return animator;
    }

    void TriggerOrPlay(Animator animator, string requestedStateOrTrigger)
    {
        if (!animator || animator.runtimeAnimatorController == null)
            return;

        if (!string.IsNullOrEmpty(requestedStateOrTrigger) && HasTriggerParameter(animator, requestedStateOrTrigger))
        {
            animator.ResetTrigger(requestedStateOrTrigger);
            animator.SetTrigger(requestedStateOrTrigger);
            return;
        }

        if (!string.IsNullOrEmpty(requestedStateOrTrigger))
        {
            int stateHash = Animator.StringToHash(requestedStateOrTrigger);
            if (animator.HasState(0, stateHash))
            {
                animator.Play(stateHash, 0, 0f);
                return;
            }
        }

        animator.Play(0, 0, 0f);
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
        float waitDuration = fallbackDefeatAnimationDuration;

        if (opp && opp.runtimeAnimatorController != null)
        {
            // Allow one frame for trigger/play to update animator state.
            yield return null;

            var state = opp.GetCurrentAnimatorStateInfo(0);
            if (state.length > 0f && !float.IsNaN(state.length) && !float.IsInfinity(state.length))
            {
                float remainingNormalized = 1f - Mathf.Repeat(state.normalizedTime, 1f);
                if (state.loop)
                    remainingNormalized = 1f;

                waitDuration = Mathf.Clamp((remainingNormalized * state.length) + defeatAnimationExtraDelay, 0.1f, 15f);
            }
        }

        if (killCamDirector != null && killCamDirector.duration > 0d)
        {
            float timelineDuration = (float)killCamDirector.duration + defeatAnimationExtraDelay;
            waitDuration = Mathf.Max(waitDuration, timelineDuration);
        }

        if (waitDuration > 0f)
            yield return new WaitForSeconds(waitDuration);

        if (gameEvents != null)
        {
            using (gameEvents.Scope(this))
                gameEvents.playerDefeat.Invoke(this);
        }

        RestoreTemporaryKillCamBindings();

        defeatSequenceCoroutine = null;
    }

    PlayableDirector PlayKillCamForOpponent(OpponentId opponent)
    {
        var director = GetKillCamDirectorForOpponent(opponent);
        if (!director || director.playableAsset == null)
            return null;

        ActivateDirectorBindings(director);
        director.time = 0d;
        director.Evaluate();
        director.Play();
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
}
