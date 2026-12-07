using System;
using System.Collections.Generic;
using UnityEngine;

public enum TableRuleId
{
    None = 0,
    AddOneD4 = 1,
    AddTwoD4 = 2,
    AddThreeD4 = 3,
    AddOneD8 = 4,
    AddTwoD8 = 5,
    AddOneD10 = 6,
    AddOneD20 = 7,
    RemoveOneD6 = 8,
    Raise = 9,
    Pass = 10,
    LongRun = 11,
    Quickie = 12,
    ForeplaySkip = 13,
    OnTheHouse = 14,
    HouseAlwaysWins = 15,
    DoubleTrouble = 16,
    TripleThreat = 17
}

public enum TableRuleEffect
{
    None,
    AddDice,
    RemoveDice,
    MinimumDeclaration,
    MaximumDeclaration,
    MatchRoundLimit,
    NextOpponent,
    AddToEveryDie,
    MultiplyEveryDie
}

/// <summary>
/// Editable table-rule configuration. Instances live in GameRules.asset so balance
/// values and player-facing copy can be changed without touching code.
/// </summary>
[Serializable]
public sealed class TableRuleDefinition
{
    public TableRuleId id;
    public bool enabled = true;
    public string displayName;
    [TextArea] public string description;
    public TableRuleEffect effect;
    [Tooltip("Dice count, round limit, flat die modifier, or multiplier depending on Effect.")]
    public int value = 1;
    public DieSides dieSides = DieSides.D6;
    public OpponentId opponent = OpponentId.None;

    public string DisplayName => string.IsNullOrWhiteSpace(displayName) ? id.ToString() : displayName;
}

/// <summary>Pure table-rule calculations shared by runtime systems and EditMode tests.</summary>
public static class TableRuleRules
{
    public static TableRuleDefinition GetDefinition(
        IReadOnlyList<TableRuleDefinition> definitions,
        TableRuleId id)
    {
        if (definitions == null || id == TableRuleId.None)
            return null;

        for (int i = 0; i < definitions.Count; i++)
        {
            TableRuleDefinition definition = definitions[i];
            if (definition != null && definition.id == id)
                return definition;
        }

        return null;
    }

    public static bool IsOwned(IReadOnlyList<TableRuleId> owned, TableRuleId id)
    {
        if (owned == null)
            return false;

        for (int i = 0; i < owned.Count; i++)
        {
            if (owned[i] == id)
                return true;
        }

        return false;
    }

    public static List<TableRuleId> BuildOffer(
        IReadOnlyList<TableRuleDefinition> definitions,
        IReadOnlyList<TableRuleId> owned,
        int offerCount,
        System.Random random,
        Predicate<TableRuleDefinition> isAvailable = null)
    {
        var candidates = new List<TableRuleId>();
        var unowned = new List<TableRuleId>();

        if (definitions == null || offerCount <= 0)
            return candidates;

        for (int i = 0; i < definitions.Count; i++)
        {
            TableRuleDefinition definition = definitions[i];
            if (definition == null || !definition.enabled || definition.id == TableRuleId.None)
                continue;
            if (isAvailable != null && !isAvailable(definition))
                continue;
            if (candidates.Contains(definition.id))
                continue;

            candidates.Add(definition.id);
            if (!IsOwned(owned, definition.id))
                unowned.Add(definition.id);
        }

        if (candidates.Count == 0)
            return new List<TableRuleId>();

        random ??= new System.Random();
        var result = new List<TableRuleId>(Math.Min(offerCount, candidates.Count));

        // A required choice must never deadlock on three already-owned cards.
        if (unowned.Count > 0)
        {
            int firstIndex = random.Next(unowned.Count);
            TableRuleId guaranteedChoice = unowned[firstIndex];
            result.Add(guaranteedChoice);
            candidates.Remove(guaranteedChoice);
        }

        while (result.Count < offerCount && candidates.Count > 0)
        {
            int index = random.Next(candidates.Count);
            result.Add(candidates[index]);
            candidates.RemoveAt(index);
        }

        // Do not always telegraph which card was force-included as the valid choice.
        for (int i = result.Count - 1; i > 0; i--)
        {
            int swapIndex = random.Next(i + 1);
            (result[i], result[swapIndex]) = (result[swapIndex], result[i]);
        }

        return result;
    }

    public static int GetWinsRequired(
        int defaultWinsRequired,
        IReadOnlyList<TableRuleDefinition> definitions,
        IReadOnlyList<TableRuleId> owned)
    {
        int winsRequired = Math.Max(1, defaultWinsRequired);
        if (owned == null)
            return winsRequired;

        // Match-length rules conflict by design; the latest acquired one wins.
        for (int i = 0; i < owned.Count; i++)
        {
            TableRuleDefinition definition = GetDefinition(definitions, owned[i]);
            if (definition == null || !definition.enabled || definition.effect != TableRuleEffect.MatchRoundLimit)
                continue;

            int maximumRounds = Math.Max(1, definition.value);
            winsRequired = maximumRounds / 2 + 1;
        }

        return winsRequired;
    }

    public static void GetDeclarationRange(
        int previousDeclarationCount,
        int availableDice,
        IReadOnlyList<TableRuleDefinition> definitions,
        IReadOnlyList<TableRuleId> owned,
        out int minimum,
        out int maximum)
    {
        availableDice = Math.Max(1, availableDice);
        minimum = 1;
        maximum = availableDice;

        if (previousDeclarationCount <= 0 || owned == null)
            return;

        int previous = Math.Clamp(previousDeclarationCount, 1, availableDice);
        for (int i = 0; i < owned.Count; i++)
        {
            TableRuleDefinition definition = GetDefinition(definitions, owned[i]);
            if (definition == null || !definition.enabled)
                continue;

            if (definition.effect == TableRuleEffect.MinimumDeclaration)
                minimum = Math.Max(minimum, previous);
            else if (definition.effect == TableRuleEffect.MaximumDeclaration)
                maximum = Math.Min(maximum, previous);
        }

        minimum = Math.Clamp(minimum, 1, availableDice);
        maximum = Math.Clamp(maximum, minimum, availableDice);
    }

    public static void ApplyScoreRules(
        ref int playerTotal,
        ref int opponentTotal,
        bool playerBust,
        bool opponentBust,
        int playerDiceCount,
        int opponentDiceCount,
        IReadOnlyList<TableRuleDefinition> definitions,
        IReadOnlyList<TableRuleId> owned)
    {
        if (owned == null)
            return;

        int addPerPlayerDie = 0;
        int addPerOpponentDie = 0;
        int multiplier = 1;

        for (int i = 0; i < owned.Count; i++)
        {
            TableRuleDefinition definition = GetDefinition(definitions, owned[i]);
            if (definition == null || !definition.enabled)
                continue;

            if (definition.effect == TableRuleEffect.AddToEveryDie)
            {
                addPerPlayerDie += definition.value;
                addPerOpponentDie += definition.value;
            }
            else if (definition.effect == TableRuleEffect.MultiplyEveryDie)
            {
                multiplier *= Math.Max(0, definition.value);
            }
        }

        if (!playerBust)
            playerTotal = Math.Max(0, (playerTotal + addPerPlayerDie * Math.Max(0, playerDiceCount)) * multiplier);
        if (!opponentBust)
            opponentTotal = Math.Max(0, (opponentTotal + addPerOpponentDie * Math.Max(0, opponentDiceCount)) * multiplier);
    }
}
