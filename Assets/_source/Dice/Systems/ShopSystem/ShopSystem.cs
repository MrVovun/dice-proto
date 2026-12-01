using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// Handles shop presentation: rolling items, moving them to inventory, and showing refresh visibility.
public class ShopSystem : SystemBase<BB_ShopState>
{
    const int DefaultRefreshCost = 1;
    const int DefaultMaxPills = 5;
    const int DefaultMaxConsumables = 3;

    BB_ShopState shopState;
    BB_GameState gameState;
    BB_GameEvents gameEvents;

    [Header("Anchors/Parents")]
    [SerializeField] Transform[] shopSlotAnchors;
    [SerializeField] Transform[] inventorySlotAnchors;
    [SerializeField] Transform shopItemsParent;
    [SerializeField] Transform inventoryItemsParent;

    [Header("Fallback catalog (if BB catalog is empty)")]
    [SerializeField] GameplayItemDatabase fallbackDatabase;
    [SerializeField] int defaultItemsPerRoll = 3;

    [Header("UI")]
    [SerializeField] GameObject refreshButton;
    [SerializeField] GameObject[] purchaseButtons;

    List<GameObject> shopSpawned = new List<GameObject>();
    List<GameObject> inventorySpawned = new List<GameObject>();

    bool cachedCursorVisible;
    CursorLockMode cachedCursorLock;

    protected override void Start()
    {
        base.Start();
        shopState = blackboard ? blackboard : GetBlackboard(DiceBlackboards.ShopState) as BB_ShopState;
        gameState = GetBlackboard(DiceBlackboards.GameState) as BB_GameState;
        gameEvents = GetBlackboard(DiceBlackboards.GameEvents) as BB_GameEvents;

        if (shopState != null)
        {
            shopState.refreshRequest.AddListener(OnRefreshRequested);
            shopState.moveRequest.AddListener(OnMoveRequested);
            shopState.shopSlots.AddListener(_ => UpdateShopControls());
        }

        if (gameState != null)
        {
            gameState.matchState.AddListener(OnMatchStateChanged);
            gameState.currentCurrency.AddListener(_ => UpdateShopControls());
            gameState.shopRefreshCost.AddListener(_ => UpdateShopControls());
            OnMatchStateChanged(gameState.matchState.Value);
        }

        if (gameEvents != null)
        {
            gameEvents.runStarted.AddListener(OnRunStarted);
            gameEvents.shopOpenRequest.AddListener(OnShopOpenRequested);
            gameEvents.shopCloseRequest.AddListener(OnShopCloseRequested);
        }
    }

    void OnRunStarted()
    {
        ClearShopVisuals();
        ClearInventoryVisuals();

        if (shopState == null)
            return;

        using (shopState.Scope(this))
        {
            shopState.shopSlots.Value = new List<BB_ShopState.ShopItemSlot>();
            shopState.inventorySlots.Value = new List<BB_ShopState.ShopItemSlot>();
        }

        UpdateShopControls();
    }

    void OnMatchStateChanged(MatchState state)
    {
        UpdateShopControls();

        if (state == MatchState.Shopping)
        {
            cachedCursorVisible = Cursor.visible;
            cachedCursorLock = Cursor.lockState;
            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;

            // Normal flow refreshes via GameEvents.shopOpenRequest.
            // Keep this fallback for setups where GameEvents isn't wired.
            if (gameEvents == null)
                RefreshShop(false);
        }
        else
        {
            Cursor.visible = cachedCursorVisible;
            Cursor.lockState = cachedCursorLock;
            ClearShopVisuals();
        }
    }

    public void OnRefreshRequested()
    {
        RefreshShop(true);
    }

    void RefreshShop(bool spendCurrency)
    {
        if (shopState == null)
            return;

        if (spendCurrency && !TrySpendCurrency(GetRefreshCost()))
            return;

        ClearShopVisuals();

        GameplayItemDatabase database = shopState.itemDatabase ? shopState.itemDatabase : fallbackDatabase;
        var pool = database ? database.Items : null;
        if (pool == null || pool.Count == 0)
            return;

        int rollCount = shopState.itemsPerRoll.Value;
        if (rollCount <= 0)
            rollCount = defaultItemsPerRoll;

        if (shopSlotAnchors != null && shopSlotAnchors.Length > 0)
            rollCount = Mathf.Min(rollCount, shopSlotAnchors.Length);

        var slots = new List<BB_ShopState.ShopItemSlot>();

        // Simple random pick without removing from pool
        for (int i = 0; i < rollCount; i++)
        {
            var definition = pool[Random.Range(0, pool.Count)];
            if (!definition || !definition.VisualPrefab)
            {
                slots.Add(null);
                continue;
            }

            var slot = new BB_ShopState.ShopItemSlot()
            {
                itemId = definition.ItemId,
                definition = definition,
                price = definition.BasePrice,
                position = (shopSlotAnchors != null && i < shopSlotAnchors.Length && shopSlotAnchors[i]) ? shopSlotAnchors[i].position : Vector3.zero
            };
            slots.Add(slot);
            SpawnShopVisual(i, slot);
        }

        using (shopState.Scope(this))
        {
            shopState.shopSlots.Value = slots;
        }

        UpdateShopControls();
    }

    void OnShopOpenRequested()
    {
        if (gameState == null || gameState.matchState.Value != MatchState.Shopping)
            return;

        RefreshShop(false);
    }

    void OnShopCloseRequested()
    {
        CloseShopAndContinue();
    }

    void OnMoveRequested(BB_ShopState.MoveRequest request)
    {
        if (shopState == null)
            return;

        var slots = shopState.shopSlots.Value;
        var inventory = shopState.inventorySlots.Value ?? new List<BB_ShopState.ShopItemSlot>();

        if (slots == null || request.fromShopIndex < 0 || request.fromShopIndex >= slots.Count)
            return;
        var slot = slots[request.fromShopIndex];
        if (slot == null || !slot.definition || !slot.definition.VisualPrefab)
            return;

        if (!CanAddToInventory(slot, inventory, out string rejectionReason))
        {
            RejectPurchase(rejectionReason);
            return;
        }

        int inventoryIndex = FindAvailableInventoryIndex(inventory, request.toInventoryIndex);
        while (inventory.Count <= inventoryIndex)
            inventory.Add(null);

        int price = Mathf.Max(0, slot.price);
        if (!TrySpendCurrency(price))
        {
            RejectPurchase("Not enough cigarettes.");
            return;
        }

        // Move to inventory
        slot.position = (inventorySlotAnchors != null && inventoryIndex < inventorySlotAnchors.Length && inventorySlotAnchors[inventoryIndex]) ? inventorySlotAnchors[inventoryIndex].position : Vector3.zero;
        inventory[inventoryIndex] = slot;

        // Clear shop slot and visuals
        slots[request.fromShopIndex] = null;
        DestroyShopVisual(request.fromShopIndex);
        if (inventorySlotAnchors != null && inventoryIndex < inventorySlotAnchors.Length)
            SpawnInventoryVisual(inventoryIndex, slot);

        using (shopState.Scope(this))
        {
            shopState.shopSlots.Value = slots;
            shopState.inventorySlots.Value = inventory;
        }

        using (shopState.Scope(this))
            shopState.itemPurchased.Invoke(slot, this);

        UpdateShopControls();
    }

    // UI helpers for purchase buttons (slots 0/1/2)
    public void PurchaseSlot0() => PurchaseSlot(0, 0);
    public void PurchaseSlot1() => PurchaseSlot(1, 1);
    public void PurchaseSlot2() => PurchaseSlot(2, 2);

    void PurchaseSlot(int fromShopIndex, int toInventoryIndex)
    {
        if (shopState == null)
            return;

        using (shopState.Scope(this))
        {
            shopState.moveRequest.Invoke(new BB_ShopState.MoveRequest()
            {
                fromShopIndex = fromShopIndex,
                toInventoryIndex = toInventoryIndex
            }, this);
        }
    }

    // Hook this to a "Continue" button in Shopping UI.
    public void CloseShopAndContinue()
    {
        if (gameState == null || gameState.matchState.Value != MatchState.Shopping)
            return;

        using (gameState.Scope(this))
            gameState.matchState.Value = MatchState.RoundDeclaration;
    }

    void SpawnShopVisual(int index, BB_ShopState.ShopItemSlot slot)
    {
        var prefab = slot != null && slot.definition ? slot.definition.VisualPrefab : null;
        if (!prefab)
            return;

        var parent = shopItemsParent ? shopItemsParent : null;
        var go = GameObject.Instantiate(prefab, slot.position, Quaternion.identity, parent);
        EnsureListSize(shopSpawned, index + 1);
        shopSpawned[index] = go;
    }

    void SpawnInventoryVisual(int index, BB_ShopState.ShopItemSlot slot)
    {
        var prefab = slot != null && slot.definition ? slot.definition.VisualPrefab : null;
        if (!prefab)
            return;

        var parent = inventoryItemsParent ? inventoryItemsParent : null;
        var go = GameObject.Instantiate(prefab, slot.position, Quaternion.identity, parent);
        EnsureListSize(inventorySpawned, index + 1);
        // Destroy any previous instance in that slot
        if (inventorySpawned[index])
            GameObject.Destroy(inventorySpawned[index]);
        inventorySpawned[index] = go;
    }

    void ClearShopVisuals()
    {
        for (int i = 0; i < shopSpawned.Count; i++)
        {
            if (shopSpawned[i])
                GameObject.Destroy(shopSpawned[i]);
        }
        shopSpawned.Clear();
    }

    void ClearInventoryVisuals()
    {
        for (int i = 0; i < inventorySpawned.Count; i++)
        {
            if (inventorySpawned[i])
                GameObject.Destroy(inventorySpawned[i]);
        }
        inventorySpawned.Clear();
    }

    void DestroyShopVisual(int index)
    {
        if (index < 0 || index >= shopSpawned.Count)
            return;

        if (shopSpawned[index])
            GameObject.Destroy(shopSpawned[index]);
        shopSpawned[index] = null;
    }

    void EnsureListSize(List<GameObject> list, int size)
    {
        while (list.Count < size)
            list.Add(null);
    }

    bool CanAddToInventory(
        BB_ShopState.ShopItemSlot candidate,
        List<BB_ShopState.ShopItemSlot> inventory,
        out string rejectionReason)
    {
        rejectionReason = null;
        if (candidate == null)
        {
            rejectionReason = "Invalid item.";
            return false;
        }

        var definition = candidate.definition;
        if (!definition)
        {
            rejectionReason = "Item definition is missing.";
            return false;
        }

        int categoryCount = CountInventoryCategory(inventory, definition.Category);
        if (definition.Category == GameplayItemCategory.Pill && categoryCount >= GetMaxPills())
        {
            rejectionReason = "Insufficient pill space.";
            return false;
        }
        if (definition.Category == GameplayItemCategory.Consumable && categoryCount >= GetMaxConsumables())
        {
            rejectionReason = "Insufficient consumable space.";
            return false;
        }
        if (definition.Category == GameplayItemCategory.DieUpgrade)
        {
            rejectionReason = "Choose a die before purchasing this upgrade.";
            return false;
        }
        if (definition.Category == GameplayItemCategory.TableRule)
        {
            rejectionReason = "Table rules are chosen after winning a match.";
            return false;
        }

        return true;
    }

    static int CountInventoryCategory(List<BB_ShopState.ShopItemSlot> inventory, GameplayItemCategory category)
    {
        if (inventory == null)
            return 0;

        int count = 0;
        for (int i = 0; i < inventory.Count; i++)
        {
            var definition = inventory[i] != null ? inventory[i].definition : null;
            if (definition && definition.Category == category)
                count++;
        }
        return count;
    }

    static int FindAvailableInventoryIndex(List<BB_ShopState.ShopItemSlot> inventory, int requestedIndex)
    {
        if (inventory == null)
            return 0;
        if (requestedIndex >= 0 && (requestedIndex >= inventory.Count || inventory[requestedIndex] == null))
            return requestedIndex;

        for (int i = 0; i < inventory.Count; i++)
        {
            if (inventory[i] == null)
                return i;
        }
        return inventory.Count;
    }

    int GetMaxPills()
    {
        int configured = shopState != null ? shopState.maxPillSlots.Value : 0;
        return configured > 0 ? configured : DefaultMaxPills;
    }

    int GetMaxConsumables()
    {
        int configured = shopState != null ? shopState.maxConsumableSlots.Value : 0;
        return configured > 0 ? configured : DefaultMaxConsumables;
    }

    void RejectPurchase(string reason)
    {
        if (shopState == null)
            return;

        using (shopState.Scope(this))
            shopState.purchaseRejected.Invoke(reason, this);
    }

    int GetRefreshCost()
    {
        if (gameState == null)
            return DefaultRefreshCost;

        int configured = gameState.shopRefreshCost.Value;
        int baseCost = configured >= 0 ? configured : DefaultRefreshCost;
        int cost = baseCost + gameState.shopRefreshCostModifier.Value;
        return Mathf.Max(0, cost);
    }

    bool TrySpendCurrency(int amount)
    {
        amount = Mathf.Max(0, amount);
        if (amount <= 0 || gameState == null)
            return true;

        if (gameState.currentCurrency.Value < amount)
            return false;

        using (gameState.Scope(this))
            gameState.currentCurrency.Value -= amount;

        return true;
    }

    void UpdateShopControls()
    {
        bool shopping = gameState != null && gameState.matchState.Value == MatchState.Shopping;
        int currency = gameState != null ? gameState.currentCurrency.Value : 0;

        if (refreshButton)
        {
            refreshButton.SetActive(shopping);
            var refreshUiButton = refreshButton.GetComponent<Button>();
            if (refreshUiButton)
                refreshUiButton.interactable = shopping && currency >= GetRefreshCost();
        }

        var slots = shopState != null ? shopState.shopSlots.Value : null;

        if (purchaseButtons == null)
            return;

        for (int i = 0; i < purchaseButtons.Length; i++)
        {
            var go = purchaseButtons[i];
            if (!go)
                continue;

            go.SetActive(shopping);

            bool hasSlot = slots != null && i >= 0 && i < slots.Count && slots[i] != null && slots[i].definition && slots[i].definition.VisualPrefab;
            int price = hasSlot ? Mathf.Max(0, slots[i].price) : 0;

            var label = go.GetComponentInChildren<TMP_Text>(true);
            if (label)
            {
                label.enableAutoSizing = true;
                label.fontSizeMin = 10f;
                label.fontSizeMax = 20f;
                label.text = hasSlot ? $"{GetSlotDisplayName(slots[i])} [{price}]" : "Sold";
            }

            var button = go.GetComponent<Button>();
            if (!button)
                continue;

            bool hasInventorySpace = !hasSlot || CanAddToInventory(slots[i], shopState.inventorySlots.Value, out _);
            button.interactable = shopping && hasSlot && hasInventorySpace && currency >= price;
        }
    }

    static string GetSlotDisplayName(BB_ShopState.ShopItemSlot slot)
    {
        if (slot.definition)
            return slot.definition.DisplayName;
        return string.IsNullOrWhiteSpace(slot.itemId) ? "Item" : slot.itemId;
    }
}
