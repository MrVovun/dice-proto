using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// Handles shop presentation: rolling items, moving them to inventory, and showing refresh visibility.
public class ShopSystem : SystemBase<BB_ShopState>
{
    [System.Serializable]
    public class ShopItemPrice
    {
        public GameObject prefab;
        public int price = 1;
    }

    const int DefaultRefreshCost = 1;

    BB_ShopState shopState;
    BB_GameState gameState;
    BB_GameEvents gameEvents;

    [Header("Anchors/Parents")]
    [SerializeField] Transform[] shopSlotAnchors;
    [SerializeField] Transform[] inventorySlotAnchors;
    [SerializeField] Transform shopItemsParent;
    [SerializeField] Transform inventoryItemsParent;

    [Header("Fallback pool (if BB pool empty)")]
    [SerializeField] List<GameObject> fallbackPool = new List<GameObject>();
    [SerializeField] int defaultItemsPerRoll = 3;
    [SerializeField] int defaultItemPrice = 1;
    [SerializeField] List<ShopItemPrice> itemPrices = new List<ShopItemPrice>();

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
            gameEvents.shopOpenRequest.AddListener(OnShopOpenRequested);
            gameEvents.shopCloseRequest.AddListener(OnShopCloseRequested);
        }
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

        List<GameObject> pool = shopState.itemPool.Value;
        if (pool == null || pool.Count == 0)
            pool = fallbackPool;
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
            var prefab = pool[Random.Range(0, pool.Count)];
            var slot = new BB_ShopState.ShopItemSlot()
            {
                id = prefab ? prefab.name : $"item_{i}",
                prefab = prefab,
                price = GetItemPrice(prefab),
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
        if (inventorySlotAnchors != null && request.toInventoryIndex >= inventorySlotAnchors.Length)
            return;

        // Ensure inventory list size
        while (inventory.Count <= request.toInventoryIndex)
            inventory.Add(null);

        var slot = slots[request.fromShopIndex];
        if (slot == null || slot.prefab == null)
            return;

        int price = Mathf.Max(0, slot.price);
        if (!TrySpendCurrency(price))
            return;

        // Move to inventory
        slot.position = (inventorySlotAnchors != null && request.toInventoryIndex < inventorySlotAnchors.Length && inventorySlotAnchors[request.toInventoryIndex]) ? inventorySlotAnchors[request.toInventoryIndex].position : Vector3.zero;
        inventory[request.toInventoryIndex] = slot;

        // Clear shop slot and visuals
        slots[request.fromShopIndex] = null;
        DestroyShopVisual(request.fromShopIndex);
        SpawnInventoryVisual(request.toInventoryIndex, slot);

        using (shopState.Scope(this))
        {
            shopState.shopSlots.Value = slots;
            shopState.inventorySlots.Value = inventory;
        }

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
        if (slot == null || slot.prefab == null)
            return;

        var parent = shopItemsParent ? shopItemsParent : null;
        var go = GameObject.Instantiate(slot.prefab, slot.position, Quaternion.identity, parent);
        EnsureListSize(shopSpawned, index + 1);
        shopSpawned[index] = go;
    }

    void SpawnInventoryVisual(int index, BB_ShopState.ShopItemSlot slot)
    {
        if (slot == null || slot.prefab == null)
            return;

        var parent = inventoryItemsParent ? inventoryItemsParent : null;
        var go = GameObject.Instantiate(slot.prefab, slot.position, Quaternion.identity, parent);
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

    int GetItemPrice(GameObject prefab)
    {
        if (itemPrices != null)
        {
            for (int i = 0; i < itemPrices.Count; i++)
            {
                var item = itemPrices[i];
                if (item != null && item.prefab == prefab)
                    return Mathf.Max(0, item.price);
            }
        }

        return Mathf.Max(0, defaultItemPrice);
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

            var button = go.GetComponent<Button>();
            if (!button)
                continue;

            bool hasSlot = slots != null && i >= 0 && i < slots.Count && slots[i] != null && slots[i].prefab != null;
            int price = hasSlot ? Mathf.Max(0, slots[i].price) : 0;
            button.interactable = shopping && hasSlot && currency >= price;
        }
    }
}
