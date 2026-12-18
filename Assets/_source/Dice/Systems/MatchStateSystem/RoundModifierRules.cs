using System;
using System.Collections.Generic;

public sealed class RoundModifierState
{
    public int emergencyIgnoresUsed;
    public int consecutivePlayerWins;

    public void ResetMatch()
    {
        emergencyIgnoresUsed = 0;
    }

    public void ResetRun()
    {
        emergencyIgnoresUsed = 0;
        consecutivePlayerWins = 0;
    }
}

/// <summary>Deterministic passive-pill processing in GDD order: bust protection, bust check, post-roll bonuses.</summary>
public static class RoundModifierRules
{
    public static void ApplyPassivePills(
        BB_GameEvents.RoundResult result,
        IReadOnlyList<GameplayItemEffect> effects,
        RoundModifierState state)
    {
        if (result == null || effects == null || state == null)
            return;

        ApplyEmergencyIgnore(result, Count(effects, GameplayItemEffect.EmergencyIgnore), state);

        // Post-roll bonuses only apply when neither participant busted.
        if (result.playerBust || result.opponentBust)
            return;

        List<int> values = result.playerValues;
        if (values == null || values.Count == 0)
            return;

        int bonus = 0;
        if (result.playerDiceCount < result.opponentDiceCount)
            bonus += AddScoreContribution(result, 3 * Count(effects, GameplayItemEffect.QuickCount), "Quick Count");
        if (result.playerDiceCount > result.opponentDiceCount)
            bonus += AddScoreContribution(result, 6 * Count(effects, GameplayItemEffect.HeavyCount), "Heavy Count");

        int sixes = 0;
        int evens = 0;
        int odds = 0;
        for (int i = 0; i < values.Count; i++)
        {
            int value = values[i];
            if (value == 6)
                sixes++;
            if (value % 2 == 0)
                evens++;
            else
                odds++;
        }

        bonus += AddScoreContribution(result, sixes * 6 * Count(effects, GameplayItemEffect.SixthSense), "Sixth Sense");
        bonus += AddScoreContribution(result, evens * 2 * Count(effects, GameplayItemEffect.EvenOddsV2), "Even Odds V2");
        bonus += AddScoreContribution(result, odds * 3 * Count(effects, GameplayItemEffect.OddEvenV2), "Odd-Even V2");

        if (TryGetUniqueExtreme(values, true, out int highest))
            bonus += AddScoreContribution(result, highest * Count(effects, GameplayItemEffect.CeilingFan), "Ceiling Fan");
        if (TryGetUniqueExtreme(values, false, out int lowest))
            bonus += AddScoreContribution(result, lowest * Count(effects, GameplayItemEffect.FloorJack), "Floor Jack");

        result.playerTotal = Math.Max(0, result.playerTotal + bonus);
    }

    static int AddScoreContribution(BB_GameEvents.RoundResult result, int amount, string source)
    {
        if (amount == 0)
            return 0;

        result.scoreContributions ??= new List<BB_GameEvents.ScoreContribution>();
        result.scoreContributions.Add(new BB_GameEvents.ScoreContribution
        {
            isPlayer = true,
            amount = amount,
            source = source
        });
        return amount;
    }

    public static int RecordOutcomeAndGetCurrencyBonus(
        RoundOutcome outcome,
        IReadOnlyList<GameplayItemEffect> effects,
        RoundModifierState state)
    {
        if (state == null)
            return 0;

        if (outcome != RoundOutcome.PlayerWin)
        {
            state.consecutivePlayerWins = 0;
            return 0;
        }

        state.consecutivePlayerWins++;
        return state.consecutivePlayerWins * Count(effects, GameplayItemEffect.LuckyCigarette);
    }

    public static int Count(IReadOnlyList<GameplayItemEffect> effects, GameplayItemEffect target)
    {
        if (effects == null)
            return 0;

        int count = 0;
        for (int i = 0; i < effects.Count; i++)
        {
            if (effects[i] == target)
                count++;
        }
        return count;
    }

    static void ApplyEmergencyIgnore(
        BB_GameEvents.RoundResult result,
        int ownedCount,
        RoundModifierState state)
    {
        if (!result.playerBust || ownedCount <= state.emergencyIgnoresUsed)
            return;
        if (result.playerValues == null)
            return;

        int firstOne = result.playerValues.IndexOf(1);
        if (firstOne < 0)
            return;

        result.playerValues.RemoveAt(firstOne);
        state.emergencyIgnoresUsed++;

        int total = 0;
        bool stillBust = false;
        for (int i = 0; i < result.playerValues.Count; i++)
        {
            int value = result.playerValues[i];
            total += value;
            stillBust |= value == 1;
        }

        result.playerBust = stillBust;
        result.playerTotal = stillBust
            ? 0
            : Math.Max(0, total + result.playerUpgradeScoreBonus);
    }

    static bool TryGetUniqueExtreme(List<int> values, bool highest, out int result)
    {
        result = 0;
        if (values == null || values.Count == 0)
            return false;

        int extreme = values[0];
        for (int i = 1; i < values.Count; i++)
            extreme = highest ? Math.Max(extreme, values[i]) : Math.Min(extreme, values[i]);

        int occurrences = 0;
        for (int i = 0; i < values.Count; i++)
        {
            if (values[i] == extreme)
                occurrences++;
        }

        if (occurrences != 1)
            return false;

        result = extreme;
        return true;
    }
}
