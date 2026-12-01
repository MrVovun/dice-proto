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

    /// <summary>Request to reroll the shop inventory.</summary>
    public BlackboardEvent refreshRequest = new BlackboardEvent();

    /// <summary>Request to move an item from a shop slot to an inventory slot.</summary>
    public BlackboardEvent<MoveRequest> moveRequest = new BlackboardEvent<MoveRequest>();

    /// <summary>Raised after a purchase has been committed.</summary>
    public BlackboardEvent<ShopItemSlot> itemPurchased = new BlackboardEvent<ShopItemSlot>();

    /// <summary>Raised with a player-facing reason when a purchase cannot be completed.</summary>
    public BlackboardEvent<string> purchaseRejected = new BlackboardEvent<string>();
}
