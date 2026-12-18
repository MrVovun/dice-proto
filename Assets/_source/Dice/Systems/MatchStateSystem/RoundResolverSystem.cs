using System.Collections;
using System.Collections.Generic;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Resolves round results from dice roll data, updates match state and counters.
/// </summary>
public class RoundResolverSystem : SystemBase<BB_Dummy>
{
    const int DefaultRoundWinReward = 3;
    const int DefaultMatchWinBonus = 5;

    [Header("Score Presentation")]
    [Tooltip("Camera used after the dice settle and while scores are presented.")]
    [SerializeField] CameraState scorePresentationCamera = CameraState.LockedOnTable;
    [Tooltip("Pause after returning to the presentation camera and before score popups appear. This gives the camera blend room to land.")]
    [Min(0f), SerializeField] float scoreRevealDelay = 0.8f;
    [Tooltip("Seconds the final dice and score popups remain visible before the round advances.")]
    [Min(0f), SerializeField] float scorePresentationDuration = 4.5f;

    BB_GameState gameState;
    BB_GameEvents gameEvents;
    BB_ShopState shopState;
    BB_GameRules gameRules;
    BB_CameraState cameraState;
    readonly RoundModifierState modifierState = new RoundModifierState();
    Coroutine scorePresentationRoutine;

    protected override void Awake()
    {
        base.Awake();
        gameState = GetBlackboard(DiceBlackboards.GameState) as BB_GameState;
        gameEvents = GetBlackboard(DiceBlackboards.GameEvents) as BB_GameEvents;
        shopState = GetBlackboard(DiceBlackboards.ShopState) as BB_ShopState;
        gameRules = GetBlackboard(DiceBlackboards.GameRules) as BB_GameRules;
        cameraState = GetBlackboard(DiceBlackboards.CameraState) as BB_CameraState;

        if (gameEvents != null)
        {
            gameEvents.rollResult.AddListener(OnRollResult);
            gameEvents.runStarted.AddListener(OnRunStarted);
        }

        if (gameState != null)
            gameState.matchState.AddListener(OnMatchStateChanged);
    }

    void OnRunStarted()
    {
        if (scorePresentationRoutine != null)
        {
            StopCoroutine(scorePresentationRoutine);
            scorePresentationRoutine = null;
        }
        modifierState.ResetRun();
    }

    void OnMatchStateChanged(MatchState state)
    {
        if (state == MatchState.MatchStarted)
            modifierState.ResetMatch();
    }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
    protected override void Update()
    {
        base.Update();

        if (Pressed(KeyCode.F6, Key.F6))
            DebugWinRound();
        else if (Pressed(KeyCode.F7, Key.F7))
            DebugLoseRound();
        else if (Pressed(KeyCode.F8, Key.F8))
            DebugWinMatch();
        else if (Pressed(KeyCode.F9, Key.F9))
            DebugTestEmergencyIgnore();
        else if (Pressed(KeyCode.F10, Key.F10))
            DebugAddCurrency();
        else if (Pressed(KeyCode.F11, Key.F11))
            DebugTestQuickCount();
        else if (Pressed(KeyCode.F12, Key.F12))
            DebugTestHeavyCount();
    }

    [ContextMenu("Debug/Win Current Round")]
    public void DebugWinRound()
    {
        ResolveDebugRound(true);
    }

    [ContextMenu("Debug/Lose Current Round")]
    public void DebugLoseRound()
    {
        ResolveDebugRound(false);
    }

    [ContextMenu("Debug/Win Current Match")]
    public void DebugWinMatch()
    {
        if (!CanUseRoundCheat())
            return;

        using (gameState.Scope(this))
            gameState.playerRoundWins.Value = GetWinsRequired() - 1;

        ResolveDebugRound(true);
    }

    [ContextMenu("Debug/Add 25 Cigarettes")]
    public void DebugAddCurrency()
    {
        if (gameState == null || gameState.gameLoopState.Value != GameLoopState.Playing)
            return;

        using (gameState.Scope(this))
            gameState.currentCurrency.Value += 25;
    }

    [ContextMenu("Debug/Test Emergency Ignore")]
    public void DebugTestEmergencyIgnore()
    {
        ResolveDebugValues(new[] { 1, 6 }, new[] { 2, 3 });
    }

    [ContextMenu("Debug/Test Quick Count")]
    public void DebugTestQuickCount()
    {
        ResolveDebugValues(new[] { 5 }, new[] { 2, 2, 2 });
    }

    [ContextMenu("Debug/Test Heavy Count")]
    public void DebugTestHeavyCount()
    {
        ResolveDebugValues(new[] { 2, 2, 2 }, new[] { 6 });
    }

    void ResolveDebugRound(bool playerWins)
    {
        if (!CanUseRoundCheat())
            return;

        OnRollResult(new BB_GameEvents.RoundResult()
        {
            playerTotal = playerWins ? 18 : 6,
            opponentTotal = playerWins ? 6 : 18,
            playerBust = false,
            opponentBust = false,
            playerDiceCount = 3,
            opponentDiceCount = 3,
            playerValues = playerWins ? new System.Collections.Generic.List<int>() { 6, 6, 6 } : new System.Collections.Generic.List<int>() { 2, 2, 2 },
            opponentValues = playerWins ? new System.Collections.Generic.List<int>() { 2, 2, 2 } : new System.Collections.Generic.List<int>() { 6, 6, 6 }
        });
    }

    void ResolveDebugValues(int[] playerValues, int[] opponentValues)
    {
        if (!CanUseRoundCheat())
            return;

        var result = new BB_GameEvents.RoundResult()
        {
            playerDiceCount = playerValues.Length,
            opponentDiceCount = opponentValues.Length,
            playerValues = new System.Collections.Generic.List<int>(playerValues),
            opponentValues = new System.Collections.Generic.List<int>(opponentValues)
        };

        for (int i = 0; i < playerValues.Length; i++)
        {
            result.playerBust |= playerValues[i] == 1;
            result.playerTotal += playerValues[i];
        }
        for (int i = 0; i < opponentValues.Length; i++)
        {
            result.opponentBust |= opponentValues[i] == 1;
            result.opponentTotal += opponentValues[i];
        }
        if (result.playerBust)
            result.playerTotal = 0;
        if (result.opponentBust)
            result.opponentTotal = 0;

        OnRollResult(result);
    }

    bool CanUseRoundCheat()
    {
        return gameState != null &&
               gameState.gameLoopState.Value == GameLoopState.Playing &&
               gameState.matchState.Value == MatchState.RoundDeclaration;
    }

    static bool Pressed(KeyCode legacyKey, Key newKey)
    {
#if ENABLE_INPUT_SYSTEM
        var keyboard = Keyboard.current;
        if (keyboard != null && keyboard[newKey].wasPressedThisFrame)
            return true;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(legacyKey))
            return true;
#endif
        return false;
    }
#endif

    void OnRollResult(BB_GameEvents.RoundResult result)
    {
        if (gameState == null || result == null || scorePresentationRoutine != null)
            return;

        var passiveEffects = GetPassivePillEffects();
        var activeConsumables = shopState != null && shopState.activeConsumables.Value != null
            ? new List<BB_ShopState.ShopItemSlot>(shopState.activeConsumables.Value)
            : new List<BB_ShopState.ShopItemSlot>();
        // The physical roll already contains die-upgrade and on-roll consumable results.
        // Post-roll consumables resolve before pills; table score rules remain last.
        ApplyConsumableScoreRules(result, activeConsumables);
        RoundModifierRules.ApplyPassivePills(result, passiveEffects, modifierState);
        ApplyTableScoreRules(result);

        // The roll camera has served its purpose. Return to the normal table view
        // before measuring screen positions for score popups.
        if (cameraState != null)
        {
            using (cameraState.Scope(this))
                cameraState.cameraState.Value = scorePresentationCamera;
        }

        if (scoreRevealDelay <= 0f && scorePresentationDuration <= 0f)
        {
            RevealScore(result);
            CompleteRound(result, passiveEffects, activeConsumables);
        }
        else
            scorePresentationRoutine = StartCoroutine(
                PresentScoreThenCompleteRound(result, passiveEffects, activeConsumables));
    }

    IEnumerator PresentScoreThenCompleteRound(
        BB_GameEvents.RoundResult result,
        List<GameplayItemEffect> passiveEffects,
        List<BB_ShopState.ShopItemSlot> activeConsumables)
    {
        if (scoreRevealDelay > 0f)
            yield return new WaitForSecondsRealtime(scoreRevealDelay);

        RevealScore(result);

        if (scorePresentationDuration > 0f)
            yield return new WaitForSecondsRealtime(scorePresentationDuration);

        scorePresentationRoutine = null;
        CompleteRound(result, passiveEffects, activeConsumables);
    }

    void RevealScore(BB_GameEvents.RoundResult result)
    {
        if (gameEvents == null || result == null)
            return;

        using (gameEvents.Scope(this))
            gameEvents.roundScoreReady.Invoke(result, this);
    }

    void CompleteRound(
        BB_GameEvents.RoundResult result,
        List<GameplayItemEffect> passiveEffects,
        List<BB_ShopState.ShopItemSlot> activeConsumables)
    {
        if (gameState == null || result == null)
            return;

        if (gameEvents != null)
        {
            using (gameEvents.Scope(this))
                gameEvents.roundScorePresentationComplete.Invoke(this);
        }

        using (gameState.Scope(this))
        {
            RoundOutcome outcome = RoundRules.Evaluate(
                result.playerTotal,
                result.opponentTotal,
                result.playerBust,
                result.opponentBust);

            if (outcome == RoundOutcome.Tie)
            {
                RoundModifierRules.RecordOutcomeAndGetCurrencyBonus(outcome, passiveEffects, modifierState);
                gameState.currentRound.Value += 1;
                gameState.matchState.Value = MatchState.RoundDeclaration;
                return;
            }

            bool playerWinsRound = outcome == RoundOutcome.PlayerWin;
            int pillCurrencyBonus = RoundModifierRules.RecordOutcomeAndGetCurrencyBonus(
                outcome,
                passiveEffects,
                modifierState);

            int rewardModifier = GetCurrencyRewardModifier();
            bool suppressRoundPayout = ConsumableRules.HasEffect(
                activeConsumables,
                GameplayItemEffect.FunGame);
            if (playerWinsRound && !suppressRoundPayout)
            {
                int roundReward = RoundRules.CalculateWinPayout(
                    GetRoundWinReward(),
                    rewardModifier,
                    result.playerDiceCount);
                if (roundReward > 0)
                    gameState.currentCurrency.Value += roundReward;
                if (pillCurrencyBonus > 0)
                    gameState.currentCurrency.Value += pillCurrencyBonus;
                if (result.playerUpgradeCurrencyBonus > 0)
                    gameState.currentCurrency.Value += result.playerUpgradeCurrencyBonus;
            }

            if (playerWinsRound)
                gameState.playerRoundWins.Value += 1;
            else
                gameState.opponentRoundWins.Value += 1;

            int winsRequired = GetWinsRequired();
            bool matchEnded = RoundRules.IsMatchComplete(
                gameState.playerRoundWins.Value,
                gameState.opponentRoundWins.Value,
                winsRequired);

            gameState.matchState.Value = MatchState.RoundEnd;

            if (matchEnded)
            {
                bool playerWonMatch = gameState.playerRoundWins.Value >= winsRequired;
                if (playerWonMatch)
                {
                    int matchBonus = GetMatchWinBonus();
                    matchBonus = Mathf.Max(0, matchBonus + rewardModifier);
                    if (matchBonus > 0)
                        gameState.currentCurrency.Value += matchBonus;
                }

                gameState.lastMatchResult.Value = playerWonMatch ? Result.Win : Result.Loss;
                gameState.matchState.Value = MatchState.MatchEnded;
            }
            else
            {
                gameState.currentRound.Value += 1;
                gameState.matchState.Value = MatchState.Shopping;

                if (gameEvents != null)
                {
                    using (gameEvents.Scope(this))
                        gameEvents.shopOpenRequest.Invoke(this);
                }
            }
        }
    }

    int GetRoundWinReward()
    {
        if (gameState == null)
            return DefaultRoundWinReward;

        int configured = gameState.roundWinReward.Value;
        return configured >= 0 ? configured : DefaultRoundWinReward;
    }

    int GetMatchWinBonus()
    {
        if (gameState == null)
            return DefaultMatchWinBonus;

        int configured = gameState.matchWinBonus.Value;
        return configured >= 0 ? configured : DefaultMatchWinBonus;
    }

    int GetCurrencyRewardModifier()
    {
        if (gameState == null)
            return 0;

        return gameState.currencyRewardModifier.Value;
    }

    System.Collections.Generic.List<GameplayItemEffect> GetPassivePillEffects()
    {
        var effects = new System.Collections.Generic.List<GameplayItemEffect>();
        if (shopState == null || shopState.inventorySlots.Value == null)
            return effects;

        var inventory = shopState.inventorySlots.Value;
        for (int i = 0; i < inventory.Count; i++)
        {
            var slot = inventory[i];
            var definition = slot != null ? slot.definition : null;
            if (definition && definition.Category == GameplayItemCategory.Pill && definition.Effect != GameplayItemEffect.None)
                effects.Add(definition.Effect);
        }
        return effects;
    }

    int GetWinsRequired()
    {
        return TableRuleRules.GetWinsRequired(
            RoundRules.WinsRequired,
            gameRules != null ? gameRules.tableRules.Value : null,
            gameState != null ? gameState.ownedTableRules.Value : null);
    }

    void ApplyTableScoreRules(BB_GameEvents.RoundResult result)
    {
        if (result == null)
            return;

        int resultPlayerBefore = result.playerTotal;
        int resultOpponentBefore = result.opponentTotal;
        int playerTotal = resultPlayerBefore;
        int opponentTotal = resultOpponentBefore;
        TableRuleRules.ApplyScoreRules(
            ref playerTotal,
            ref opponentTotal,
            result.playerBust,
            result.opponentBust,
            result.playerDiceCount,
            result.opponentDiceCount,
            gameRules != null ? gameRules.tableRules.Value : null,
            gameState != null ? gameState.ownedTableRules.Value : null);
        result.playerTotal = playerTotal;
        result.opponentTotal = opponentTotal;

        int playerDelta = playerTotal - resultPlayerBefore;
        int opponentDelta = opponentTotal - resultOpponentBefore;
        AddScoreContribution(result, true, playerDelta, "Table rules");
        AddScoreContribution(result, false, opponentDelta, "Table rules");
    }

    void ApplyConsumableScoreRules(
        BB_GameEvents.RoundResult result,
        List<BB_ShopState.ShopItemSlot> activeConsumables)
    {
        if (result == null || activeConsumables == null)
            return;

        var single = new List<BB_ShopState.ShopItemSlot>(1);
        for (int i = 0; i < activeConsumables.Count; i++)
        {
            BB_ShopState.ShopItemSlot slot = activeConsumables[i];
            GameplayItemDefinition definition = slot != null ? slot.definition : null;
            int playerBefore = result.playerTotal;
            int opponentBefore = result.opponentTotal;
            single.Clear();
            single.Add(slot);
            ConsumableRules.ApplyPostRoll(result, single);

            string source = definition ? definition.DisplayName : "Consumable";
            AddScoreContribution(result, true, result.playerTotal - playerBefore, source);
            AddScoreContribution(result, false, result.opponentTotal - opponentBefore, source);
        }
    }

    static void AddScoreContribution(
        BB_GameEvents.RoundResult result,
        bool isPlayer,
        int amount,
        string source)
    {
        if (result == null || amount == 0)
            return;

        result.scoreContributions ??= new List<BB_GameEvents.ScoreContribution>();
        result.scoreContributions.Add(new BB_GameEvents.ScoreContribution
        {
            isPlayer = isPlayer,
            amount = amount,
            source = source
        });
    }

    void OnDestroy()
    {
        if (gameEvents != null)
        {
            gameEvents.rollResult.RemoveListener(OnRollResult);
            gameEvents.runStarted.RemoveListener(OnRunStarted);
        }
        if (gameState != null)
            gameState.matchState.RemoveListener(OnMatchStateChanged);
    }
}
