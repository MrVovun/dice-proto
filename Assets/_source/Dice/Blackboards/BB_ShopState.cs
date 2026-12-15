using System;
using System.Collections.Generic;
using BlackboardSource;
using UnityEngine;

[CreateAssetMenu(fileName = "ShopState", menuName = "_Dice/Blackboard/ShopState", order = -1000)]
public class BB_ShopState : Blackboard
{
    [Serializable]
    public class ShopItemSlot
    {
        public string itemId;
        public GameplayItemDefinition definition;
        public int price;
        public Vector3 position;
    }

    [Serializable]
    public class MoveRequest
    {
        public int fromShopIndex;
        public int toInventoryIndex;
    }

    /// <summary>Master item catalog used by the shop and future save/load resolution.</summary>
    public GameplayItemDatabase itemDatabase;

    /// <summary>How many items to roll each refresh.</summary>
    public BlackboardValue<int> itemsPerRoll = new BlackboardValue<int>();
    public BlackboardValue<int> maxPillSlots = new BlackboardValue<int>();
    public BlackboardValue<int> maxConsumableSlots = new BlackboardValue<int>();

    /// <summary>Current items shown in the shop slots.</summary>
    public BlackboardValue<List<ShopItemSlot>> shopSlots = new BlackboardValue<List<ShopItemSlot>>();

    /// <summary>Items already purchased / placed on the player side.</summary>
    public BlackboardValue<List<ShopItemSlot>> inventorySlots = new BlackboardValue<List<ShopItemSlot>>();

    /// <summary>Consumables committed during the current declaration and resolved by the roll pipeline.</summary>
    public BlackboardValue<List<ShopItemSlot>> activeConsumables = new BlackboardValue<List<ShopItemSlot>>();

    /// <summary>True while keyboard focus is on the consumable row instead of the dice row.</summary>
    public BlackboardValue<bool> consumableNavigationActive = new BlackboardValue<bool>();

    /// <summary>Actual inventory slot currently focused in the consumable row. -1 means none.</summary>
    public BlackboardValue<int> consumableNavigationIndex = new BlackboardValue<int>();

    /// <summary>Shop slot waiting for the player to choose an eligible die. -1 means inactive.</summary>
    public BlackboardValue<int> pendingDieUpgradeShopIndex = new BlackboardValue<int>();

    /// <summary>
    /// Current keyboard-navigation entry. Item slots start at zero, followed by
    /// Refresh and Continue. -1 means shopping navigation is inactive.
    /// </summary>
    public BlackboardValue<int> navigationIndex = new BlackboardValue<int>();

    /// <summary>Request to reroll the shop inventory.</summary>
    public BlackboardEvent refreshRequest = new BlackboardEvent();

    /// <summary>Request to move an item from a shop slot to an inventory slot.</summary>
    public BlackboardEvent<MoveRequest> moveRequest = new BlackboardEvent<MoveRequest>();

    /// <summary>Raised after a purchase has been committed.</summary>
    public BlackboardEvent<ShopItemSlot> itemPurchased = new BlackboardEvent<ShopItemSlot>();

    /// <summary>Raised after a consumable is committed and removed from inventory.</summary>
    public BlackboardEvent<ShopItemSlot> consumableUsed = new BlackboardEvent<ShopItemSlot>();

    /// <summary>Player-facing consumable usage/rejection message.</summary>
    public BlackboardEvent<string> consumableFeedback = new BlackboardEvent<string>();

    /// <summary>Raised by dice selection after the player confirms a target.</summary>
    public BlackboardEvent<BaseDie> dieUpgradeTargetRequest = new BlackboardEvent<BaseDie>();

    /// <summary>Raised when the pending die upgrade should be canceled without charging.</summary>
    public BlackboardEvent dieUpgradeCancelRequest = new BlackboardEvent();

    /// <summary>Raised with a player-facing reason when a purchase cannot be completed.</summary>
    public BlackboardEvent<string> purchaseRejected = new BlackboardEvent<string>();
}

/// <summary>Pure consumable resolution shared by declaration and round-result systems.</summary>
public static class ConsumableRules
{
    public static bool HasEffect(
        IReadOnlyList<BB_ShopState.ShopItemSlot> active,
        GameplayItemEffect effect)
    {
        if (active == null)
            return false;

        for (int i = 0; i < active.Count; i++)
        {
            GameplayItemDefinition definition = GetDefinition(active[i]);
            if (definition && definition.Effect == effect)
                return true;
        }
        return false;
    }

    public static int GetOpponentDiceCountAdjustment(
        IReadOnlyList<BB_ShopState.ShopItemSlot> active)
    {
        if (active == null)
            return 0;

        int adjustment = 0;
        for (int i = 0; i < active.Count; i++)
        {
            GameplayItemDefinition definition = GetDefinition(active[i]);
            if (!definition)
                continue;

            int amount = PositiveOrDefault(definition.ConsumableValue, 1);
            switch (definition.Effect)
            {
                case GameplayItemEffect.Yoinker:
                case GameplayItemEffect.SoftTouch:
                    adjustment -= amount;
                    break;
                case GameplayItemEffect.IronHand:
                    adjustment += amount;
                    break;
            }
        }
        return adjustment;
    }

    /// <summary>
    /// Resolves post-roll die theft before pills and table rules. A stolen 1 transfers
    /// its bust risk as well as its value, because the die becomes part of the player's roll.
    /// </summary>
    public static void ApplyPostRoll(
        BB_GameEvents.RoundResult result,
        IReadOnlyList<BB_ShopState.ShopItemSlot> active)
    {
        if (result == null || active == null)
            return;

        for (int i = 0; i < active.Count; i++)
        {
            GameplayItemDefinition definition = GetDefinition(active[i]);
            if (!definition)
                continue;

            switch (definition.Effect)
            {
                case GameplayItemEffect.ReverseGrabber:
                    StealExtremeOpponentDie(result, false);
                    break;
                case GameplayItemEffect.Grabber:
                    StealExtremeOpponentDie(result, true);
                    break;
            }
        }
    }

    public static int PositiveOrDefault(int configured, int fallback)
    {
        return configured > 0 ? configured : fallback;
    }

    static GameplayItemDefinition GetDefinition(BB_ShopState.ShopItemSlot slot)
    {
        GameplayItemDefinition definition = slot != null ? slot.definition : null;
        return definition && definition.Category == GameplayItemCategory.Consumable
            ? definition
            : null;
    }

    static void StealExtremeOpponentDie(BB_GameEvents.RoundResult result, bool highest)
    {
        if (result.opponentValues == null || result.opponentValues.Count == 0)
            return;
        if (result.playerValues == null)
            result.playerValues = new List<int>();

        int extremeIndex = 0;
        int extremeValue = result.opponentValues[0];
        for (int i = 1; i < result.opponentValues.Count; i++)
        {
            int candidate = result.opponentValues[i];
            if ((highest && candidate > extremeValue) || (!highest && candidate < extremeValue))
            {
                extremeValue = candidate;
                extremeIndex = i;
            }
        }

        result.opponentValues.RemoveAt(extremeIndex);
        result.playerValues.Add(extremeValue);
        Recalculate(result);
    }

    static void Recalculate(BB_GameEvents.RoundResult result)
    {
        result.playerDiceCount = result.playerValues != null ? result.playerValues.Count : 0;
        result.opponentDiceCount = result.opponentValues != null ? result.opponentValues.Count : 0;
        result.playerBust = ContainsOne(result.playerValues);
        result.opponentBust = ContainsOne(result.opponentValues);

        result.playerTotal = result.playerBust
            ? 0
            : Math.Max(0, Sum(result.playerValues) + result.playerUpgradeScoreBonus);
        result.opponentTotal = result.opponentBust ? 0 : Sum(result.opponentValues);
    }

    static bool ContainsOne(List<int> values)
    {
        return values != null && values.Contains(1);
    }

    static int Sum(List<int> values)
    {
        int sum = 0;
        if (values == null)
            return sum;
        for (int i = 0; i < values.Count; i++)
            sum += values[i];
        return sum;
    }
}
