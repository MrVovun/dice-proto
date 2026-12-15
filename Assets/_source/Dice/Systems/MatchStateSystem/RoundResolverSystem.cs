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

    BB_GameState gameState;
    BB_GameEvents gameEvents;
    BB_ShopState shopState;
    BB_GameRules gameRules;
    readonly RoundModifierState modifierState = new RoundModifierState();

    protected override void Awake()
    {
        base.Awake();
        gameState = GetBlackboard(DiceBlackboards.GameState) as BB_GameState;
        gameEvents = GetBlackboard(DiceBlackboards.GameEvents) as BB_GameEvents;
        shopState = GetBlackboard(DiceBlackboards.ShopState) as BB_ShopState;
        gameRules = GetBlackboard(DiceBlackboards.GameRules) as BB_GameRules;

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
        if (gameState == null || result == null)
            return;

        var passiveEffects = GetPassivePillEffects();
        var activeConsumables = shopState != null ? shopState.activeConsumables.Value : null;
        // The physical roll already contains die-upgrade and on-roll consumable results.
        // Post-roll consumables resolve before pills; table score rules remain last.
        ConsumableRules.ApplyPostRoll(result, activeConsumables);
        RoundModifierRules.ApplyPassivePills(result, passiveEffects, modifierState);
        ApplyTableScoreRules(result);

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

        int playerTotal = result.playerTotal;
        int opponentTotal = result.opponentTotal;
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
    }
}
