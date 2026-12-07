using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Builds a run-specific opponent order (fixed first/last + random middle) and applies per-match difficulty modifiers.
/// </summary>
public class OpponentSelectionSystem : SystemBase<BB_Dummy>
{
    [SerializeField] OpponentId[] opponents;

    const int DefaultMatchesPerAnte = 5;

    BB_GameState gameState;
    BB_GameRules gameRules;
    BB_AnimationState animationState;
    BB_GameEvents gameEvents;

    readonly List<OpponentId> runOpponentOrder = new List<OpponentId>();

    protected override void Awake()
    {
        base.Awake();
        gameState = GetBlackboard(DiceBlackboards.GameState) as BB_GameState;
        gameRules = GetBlackboard(DiceBlackboards.GameRules) as BB_GameRules;
        animationState = GetBlackboard(DiceBlackboards.AnimationState) as BB_AnimationState;
        gameEvents = GetBlackboard(DiceBlackboards.GameEvents) as BB_GameEvents;

        if (gameState != null)
        {
            gameState.matchState.AddListener(OnMatchStateChanged);
            gameState.runState.AddListener(OnRunStateChanged);
        }
    }

    void OnRunStateChanged(RunState state)
    {
        if (state == RunState.NewRunStarted)
            BuildRunOpponentOrder();
    }

    void OnMatchStateChanged(MatchState state)
    {
        if (state == MatchState.MatchStarted)
            SelectCurrentOpponent();
    }

    void SelectCurrentOpponent()
    {
        if (runOpponentOrder.Count == 0)
            BuildRunOpponentOrder();

        OpponentId opp = OpponentId.None;
        BB_GameRules.MatchProfile profile = GetProfileForCurrentMatch();

        OpponentId overrideOpponent = gameState != null
            ? gameState.nextOpponentOverride.Value
            : OpponentId.None;
        opp = overrideOpponent != OpponentId.None
            ? overrideOpponent
            : GetRunOpponentForCurrentMatch();

        if (overrideOpponent != OpponentId.None && gameState != null)
        {
            using (gameState.Scope(this))
                gameState.nextOpponentOverride.Value = OpponentId.None;
        }

        if (profile != null)
            ApplyProfile(profile);
        else
            ApplyDefaultProfileValues();

        if (opp == OpponentId.None)
            opp = GetFallbackOpponentForCurrentMatch();

        if (opp == OpponentId.None)
            return;

        if (gameState != null)
        {
            using (gameState.Scope(this))
            {
                gameState.currentDifficultyTier.Value = Mathf.Max(1, gameState.currentDifficultyTier.Value);
            }
        }

        if (animationState != null)
        {
            using (animationState.Scope(this))
            {
                animationState.currentOpponent.Value = opp;
            }
        }

        if (gameEvents != null)
        {
            using (gameEvents.Scope(this))
            {
                gameEvents.opponentChosen.Invoke(opp, this);
            }
        }
    }

    void BuildRunOpponentOrder()
    {
        runOpponentOrder.Clear();

        int totalMatches = GetTotalMatchesPerAnte();
        if (totalMatches <= 0)
            return;

        OpponentId first = GetConfiguredFirstOpponent();
        OpponentId final = GetConfiguredFinalOpponent(first);

        if (totalMatches == 1)
        {
            runOpponentOrder.Add(first);
            return;
        }

        runOpponentOrder.Add(first);

        int middleCount = Mathf.Max(0, totalMatches - 2);
        List<OpponentId> middlePool = GetMiddleOpponentPool(first, final);
        bool allowRepeats = gameRules != null && gameRules.allowRandomOpponentRepeats.Value;
        List<OpponentId> nonRepeatingBag = new List<OpponentId>(middlePool);

        for (int i = 0; i < middleCount; i++)
        {
            OpponentId drawn = DrawMiddleOpponent(middlePool, nonRepeatingBag, allowRepeats, first, final);
            runOpponentOrder.Add(drawn);
        }

        runOpponentOrder.Add(final);
    }

    BB_GameRules.MatchProfile GetProfileForCurrentMatch()
    {
        if (gameRules == null)
            return null;

        List<BB_GameRules.MatchProfile> profiles = gameRules.matchProfiles.Value;
        if (profiles == null || profiles.Count == 0)
            return null;

        int matchIndex = Mathf.Max(0, GetCurrentMatchIndexZeroBased());
        matchIndex = Mathf.Clamp(matchIndex, 0, profiles.Count - 1);
        return profiles[matchIndex];
    }

    OpponentId GetRunOpponentForCurrentMatch()
    {
        if (runOpponentOrder.Count == 0)
            return OpponentId.None;

        int index = Mathf.Clamp(GetCurrentMatchIndexZeroBased(), 0, runOpponentOrder.Count - 1);
        return runOpponentOrder[index];
    }

    OpponentId GetFallbackOpponentForCurrentMatch()
    {
        if (opponents == null || opponents.Length == 0)
            return OpponentId.None;

        int index = Mathf.Clamp(GetCurrentMatchIndexZeroBased(), 0, opponents.Length - 1);

        return opponents[index];
    }

    int GetCurrentMatchIndexZeroBased()
    {
        if (gameState == null)
            return 0;

        int currentMatch = gameState.currentMatch.Value;
        if (currentMatch <= 0)
            currentMatch = 1;

        return currentMatch - 1;
    }

    int GetCurrentMatchNumber()
    {
        return GetCurrentMatchIndexZeroBased() + 1;
    }

    int GetTotalMatchesPerAnte()
    {
        if (gameRules == null)
            return DefaultMatchesPerAnte;

        int configured = gameRules.matchesPerAnte.Value;
        if (configured <= 0)
            return DefaultMatchesPerAnte;

        return configured;
    }

    OpponentId GetConfiguredFirstOpponent()
    {
        if (gameRules != null && gameRules.firstOpponent.Value != OpponentId.None)
            return gameRules.firstOpponent.Value;

        OpponentId fallback = GetFallbackOpponentAtIndex(0);
        if (fallback != OpponentId.None)
            return fallback;

        return OpponentId.Whisperer;
    }

    OpponentId GetConfiguredFinalOpponent(OpponentId first)
    {
        if (gameRules != null && gameRules.finalOpponent.Value != OpponentId.None)
            return gameRules.finalOpponent.Value;

        OpponentId fallbackLast = GetFallbackOpponentAtIndex(GetTotalMatchesPerAnte() - 1);
        if (fallbackLast != OpponentId.None && fallbackLast != first)
            return fallbackLast;

        return OpponentId.Jester;
    }

    OpponentId GetFallbackOpponentAtIndex(int index)
    {
        if (opponents == null || opponents.Length == 0)
            return OpponentId.None;

        index = Mathf.Clamp(index, 0, opponents.Length - 1);
        return opponents[index];
    }

    List<OpponentId> GetMiddleOpponentPool(OpponentId first, OpponentId final)
    {
        List<OpponentId> pool = new List<OpponentId>();

        if (gameRules != null && gameRules.randomOpponentPool.Value != null)
        {
            var configuredPool = gameRules.randomOpponentPool.Value;
            for (int i = 0; i < configuredPool.Count; i++)
            {
                var value = configuredPool[i];
                if (value == OpponentId.None || value == first || value == final)
                    continue;
                if (!pool.Contains(value))
                    pool.Add(value);
            }
        }

        if (pool.Count == 0 && opponents != null)
        {
            for (int i = 0; i < opponents.Length; i++)
            {
                var value = opponents[i];
                if (value == OpponentId.None || value == first || value == final)
                    continue;
                if (!pool.Contains(value))
                    pool.Add(value);
            }
        }

        if (pool.Count == 0)
        {
            Array values = Enum.GetValues(typeof(OpponentId));
            for (int i = 0; i < values.Length; i++)
            {
                var value = (OpponentId)values.GetValue(i);
                if (value == OpponentId.None || value == first || value == final)
                    continue;
                if (!pool.Contains(value))
                    pool.Add(value);
            }
        }

        return pool;
    }

    OpponentId DrawMiddleOpponent(List<OpponentId> pool, List<OpponentId> nonRepeatingBag, bool allowRepeats, OpponentId first, OpponentId final)
    {
        if (pool == null || pool.Count == 0)
            return first != OpponentId.None ? first : final;

        if (allowRepeats)
            return pool[UnityEngine.Random.Range(0, pool.Count)];

        if (nonRepeatingBag.Count == 0)
            nonRepeatingBag.AddRange(pool);

        int randomIndex = UnityEngine.Random.Range(0, nonRepeatingBag.Count);
        OpponentId pick = nonRepeatingBag[randomIndex];
        nonRepeatingBag.RemoveAt(randomIndex);
        return pick;
    }

    int GetDefaultBaseDiceCountForCurrentMatch()
    {
        int match = Mathf.Max(1, GetCurrentMatchNumber());
        return Mathf.Min(5, match + 1);
    }

    void ApplyProfile(BB_GameRules.MatchProfile profile)
    {
        if (gameState == null || profile == null)
            return;

        int baseDice = profile.opponentBaseDiceCount > 0 ? profile.opponentBaseDiceCount : GetDefaultBaseDiceCountForCurrentMatch();

        using (gameState.Scope(this))
        {
            gameState.currentDifficultyTier.Value = Mathf.Max(1, profile.difficultyTier);
            gameState.opponentBaseDiceCount.Value = Mathf.Max(1, baseDice);
            gameState.opponentSkillDiceBonus.Value = 0;
            gameState.opponentDiceCountOffset.Value = profile.opponentDiceCountOffset;
            gameState.opponentMinDiceCount.Value = Mathf.Max(0, profile.opponentMinDiceCount);
            gameState.opponentMaxDiceCount.Value = Mathf.Max(0, profile.opponentMaxDiceCount);
            gameState.currencyRewardModifier.Value = profile.currencyRewardModifier;
            gameState.shopRefreshCostModifier.Value = profile.shopRefreshCostModifier;
        }
    }

    void ApplyDefaultProfileValues()
    {
        if (gameState == null)
            return;

        int baseDice = GetDefaultBaseDiceCountForCurrentMatch();

        using (gameState.Scope(this))
        {
            gameState.currentDifficultyTier.Value = 1;
            gameState.opponentBaseDiceCount.Value = Mathf.Max(1, baseDice);
            gameState.opponentSkillDiceBonus.Value = 0;
            gameState.opponentDiceCountOffset.Value = 0;
            gameState.opponentMinDiceCount.Value = 1;
            gameState.opponentMaxDiceCount.Value = 6;
            gameState.currencyRewardModifier.Value = 0;
            gameState.shopRefreshCostModifier.Value = 0;
        }
    }
}
