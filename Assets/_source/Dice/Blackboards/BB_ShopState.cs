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
        public string id;
        public GameObject prefab;
        public int price;
        public Vector3 position;
    }

    [Serializable]
    public class MoveRequest
    {
        public int fromShopIndex;
        public int toInventoryIndex;
    }

    /// <summary>Pool to draw from when refreshing the shop.</summary>
    public BlackboardValue<List<GameObject>> itemPool = new BlackboardValue<List<GameObject>>();

    /// <summary>How many items to roll each refresh.</summary>
    public BlackboardValue<int> itemsPerRoll = new BlackboardValue<int>();

    /// <summary>Current items shown in the shop slots.</summary>
    public BlackboardValue<List<ShopItemSlot>> shopSlots = new BlackboardValue<List<ShopItemSlot>>();

    /// <summary>Items already purchased / placed on the player side.</summary>
    public BlackboardValue<List<ShopItemSlot>> inventorySlots = new BlackboardValue<List<ShopItemSlot>>();

    /// <summary>Request to reroll the shop inventory.</summary>
    public BlackboardEvent refreshRequest = new BlackboardEvent();

    /// <summary>Request to move an item from a shop slot to an inventory slot.</summary>
    public BlackboardEvent<MoveRequest> moveRequest = new BlackboardEvent<MoveRequest>();
}
