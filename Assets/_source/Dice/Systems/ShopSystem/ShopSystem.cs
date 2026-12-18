using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// Handles shop presentation: rolling items, moving them to inventory, and showing refresh visibility.
public class ShopSystem : SystemBase<BB_ShopState>
{
    const int DefaultRefreshCost = 1;
    const int DefaultMaxPills = 5;
    const int DefaultMaxConsumables = 3;

    BB_ShopState shopState;
    BB_GameState gameState;
    BB_GameEvents gameEvents;
    BB_CameraState cameraState;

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
    [SerializeField] GameObject continueButton;
    [Tooltip("Optional fallback for mouse users. Keyboard navigation remains active either way.")]
    [SerializeField] bool allowMouseControls;
    [Tooltip("Legacy purchase buttons are no longer required. Enable only if mouse purchasing is still desired.")]
    [SerializeField] bool showLegacyPurchaseButtons;
    [SerializeField] GameObject[] purchaseButtons;
    [Tooltip("Optional scene-authored text shown while a die upgrade is waiting for a target.")]
    [SerializeField] TMP_Text dieUpgradeSelectionText;

    [Header("Keyboard Navigation")]
    [Tooltip("Scale multiplier for the active physical shop item.")]
    [Min(1f), SerializeField] float selectedItemScale = 1.15f;
    [Tooltip("World-space lift for the active physical shop item.")]
    [Min(0f), SerializeField] float selectedItemLift = 0.05f;
    [Tooltip("Material used by the enlarged selection mesh. The dice outline material is suitable.")]
    [SerializeField] Material itemSelectionMaterial;
    [Tooltip("Relative size of the outline mesh created around each shop item.")]
    [Min(1.001f), SerializeField] float itemSelectionOutlineScale = 1.06f;
    [Tooltip("Scale multiplier for the active Refresh or Continue control.")]
    [Min(1f), SerializeField] float selectedActionScale = 1.08f;
    [SerializeField] bool wrapKeyboardNavigation = true;
    [Tooltip("Optional scene-authored hint, for example: A/D Browse - Space Select.")]
    [SerializeField] TMP_Text shopNavigationHintText;

    List<GameObject> shopSpawned = new List<GameObject>();
    List<Vector3> shopSpawnedBasePositions = new List<Vector3>();
    List<Vector3> shopSpawnedBaseScales = new List<Vector3>();
    List<Renderer> shopSelectionHighlights = new List<Renderer>();
    List<GameObject> inventorySpawned = new List<GameObject>();
    List<Vector3> inventorySpawnedBasePositions = new List<Vector3>();
    List<Vector3> inventorySpawnedBaseScales = new List<Vector3>();
    List<Renderer> inventorySelectionHighlights = new List<Renderer>();

    bool cachedCursorVisible;
    CursorLockMode cachedCursorLock;
    CameraState cameraStateBeforeUpgradeSelection;
    bool hasCameraStateBeforeUpgradeSelection;
    string dieUpgradeSelectionFeedback;
    Vector3 refreshButtonBaseScale = Vector3.one;
    Vector3 continueButtonBaseScale = Vector3.one;
    int lastItemNavigationIndex;
    int pendingShopPriceModifier;
    int activeShopPriceModifier;
    bool shoppingInspectionActive;

    protected override void Start()
    {
        base.Start();
        shopState = blackboard ? blackboard : GetBlackboard(DiceBlackboards.ShopState) as BB_ShopState;
        gameState = GetBlackboard(DiceBlackboards.GameState) as BB_GameState;
        gameEvents = GetBlackboard(DiceBlackboards.GameEvents) as BB_GameEvents;
        cameraState = GetBlackboard(DiceBlackboards.CameraState) as BB_CameraState;
        if (refreshButton)
            refreshButtonBaseScale = refreshButton.transform.localScale;
        if (continueButton)
            continueButtonBaseScale = continueButton.transform.localScale;

        if (shopState != null)
        {
            shopState.refreshRequest.AddListener(OnRefreshRequested);
            shopState.moveRequest.AddListener(OnMoveRequested);
            shopState.dieUpgradeTargetRequest.AddListener(OnDieUpgradeTargetRequested);
            shopState.dieUpgradeCancelRequest.AddListener(OnDieUpgradeCancelRequested);
            shopState.shopSlots.AddListener(OnShopSlotsChanged);
            SetPendingUpgradeIndex(-1);
            SetNavigationIndex(-1);
            SetConsumableNavigation(false, -1);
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
        ClearPendingDieUpgrade(false);
        ClearShopVisuals();
        ClearInventoryVisuals();

        if (shopState == null)
            return;

        using (shopState.Scope(this))
        {
            shopState.shopSlots.Value = new List<BB_ShopState.ShopItemSlot>();
            shopState.inventorySlots.Value = new List<BB_ShopState.ShopItemSlot>();
            shopState.activeConsumables.Value = new List<BB_ShopState.ShopItemSlot>();
        }
        SetConsumableNavigation(false, -1);
        pendingShopPriceModifier = 0;
        activeShopPriceModifier = 0;

        UpdateShopControls();
    }

    protected override void Update()
    {
        base.Update();
        if (UpdateShoppingInspection())
            return;

        if (!IsShopNavigationEnabled())
        {
            UpdateConsumableNavigation();
            return;
        }

        if (Pressed(KeyCode.A, Key.A) || Pressed(KeyCode.LeftArrow, Key.LeftArrow))
            MoveHorizontalNavigation(-1);
        else if (Pressed(KeyCode.D, Key.D) || Pressed(KeyCode.RightArrow, Key.RightArrow))
            MoveHorizontalNavigation(1);

        if (Pressed(KeyCode.W, Key.W) || Pressed(KeyCode.UpArrow, Key.UpArrow))
            MoveVerticalNavigation(-1);
        else if (Pressed(KeyCode.S, Key.S) || Pressed(KeyCode.DownArrow, Key.DownArrow))
            MoveVerticalNavigation(1);

        if (Pressed(KeyCode.Space, Key.Space))
            ActivateNavigationSelection();
    }

    void OnMatchStateChanged(MatchState state)
    {
        if (state != MatchState.Shopping && GetPendingUpgradeIndex() >= 0)
            ClearPendingDieUpgrade(false);

        UpdateShopControls();

        if (state == MatchState.Shopping)
        {
            shoppingInspectionActive = false;
            SetConsumableNavigation(false, -1);
            cachedCursorVisible = Cursor.visible;
            cachedCursorLock = Cursor.lockState;
            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;

            // Normal flow refreshes via GameEvents.shopOpenRequest.
            // Keep this fallback for setups where GameEvents isn't wired.
            if (gameEvents == null)
            {
                ActivatePendingShopPriceModifier();
                RefreshShop(false);
            }

            EnsureNavigationSelectionValid(1);
        }
        else
        {
            shoppingInspectionActive = false;
            SetNavigationIndex(-1);
            Cursor.visible = cachedCursorVisible;
            Cursor.lockState = cachedCursorLock;
            ClearShopVisuals();
        }

        if (state == MatchState.RoundDeclaration)
        {
            SetConsumableNavigation(false, -1);
            using (shopState.Scope(this))
                shopState.activeConsumables.Value = new List<BB_ShopState.ShopItemSlot>();
        }
        else if (state != MatchState.RoundEnd)
        {
            SetConsumableNavigation(false, -1);
        }
    }

    public void OnRefreshRequested()
    {
        if (IsDieUpgradeSelectionActive())
        {
            RejectPurchase("Finish or cancel die selection first.");
            return;
        }

        RefreshShop(true);
    }

    void RefreshShop(bool spendCurrency)
    {
        if (shopState == null)
            return;

        if (spendCurrency && !TrySpendCurrency(GetRefreshCost()))
        {
            RejectPurchase("Not enough cigarettes.");
            return;
        }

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
                price = Mathf.Max(0, definition.BasePrice + activeShopPriceModifier),
                position = (shopSlotAnchors != null && i < shopSlotAnchors.Length && shopSlotAnchors[i]) ? shopSlotAnchors[i].position : Vector3.zero
            };
            slots.Add(slot);
            SpawnShopVisual(i, slot);
        }

        using (shopState.Scope(this))
        {
            shopState.shopSlots.Value = slots;
        }

        SetNavigationIndex(FindFirstNavigableEntry());
        UpdateShopControls();
    }

    void OnShopOpenRequested()
    {
        if (gameState == null || gameState.matchState.Value != MatchState.Shopping)
            return;

        ActivatePendingShopPriceModifier();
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

        if (slot.definition.Category == GameplayItemCategory.DieUpgrade)
        {
            BeginDieUpgradeSelection(request.fromShopIndex, slot);
            return;
        }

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

        if (IsDieUpgradeSelectionActive())
            ClearPendingDieUpgrade(true);

        activeShopPriceModifier = 0;

        using (gameState.Scope(this))
            gameState.matchState.Value = MatchState.RoundDeclaration;
    }

    void OnShopSlotsChanged(List<BB_ShopState.ShopItemSlot> _)
    {
        EnsureNavigationSelectionValid(1);
        UpdateShopControls();
    }

    bool IsShopNavigationEnabled()
    {
        return gameState != null && gameState.matchState.Value == MatchState.Shopping &&
               !IsDieUpgradeSelectionActive() && !shoppingInspectionActive;
    }

    bool UpdateShoppingInspection()
    {
        bool shopping = gameState != null && gameState.matchState.Value == MatchState.Shopping;
        if (!shopping)
        {
            shoppingInspectionActive = false;
            return false;
        }

        // A purchased die upgrade already owns the dice camera until a target is chosen.
        if (IsDieUpgradeSelectionActive())
        {
            shoppingInspectionActive = false;
            return false;
        }

        if (Pressed(KeyCode.V, Key.V))
        {
            shoppingInspectionActive = !shoppingInspectionActive;
            if (cameraState != null)
            {
                using (cameraState.Scope(this))
                    cameraState.cameraState.Value = shoppingInspectionActive
                        ? CameraState.LockedOnDiceRoll
                        : CameraState.LockedOnJester;
            }
            UpdateNavigationVisuals();
        }

        return shoppingInspectionActive;
    }

    void UpdateConsumableNavigation()
    {
        if (shopState == null || gameState == null ||
            gameState.matchState.Value != MatchState.RoundDeclaration ||
            (cameraState != null && cameraState.cameraState.Value != CameraState.LockedOnDiceRoll))
        {
            if (shopState != null && shopState.consumableNavigationActive.Value)
                SetConsumableNavigation(false, -1);
            UpdateInventoryNavigationVisuals();
            return;
        }

        bool active = shopState.consumableNavigationActive.Value;
        if (!active)
        {
            if ((Pressed(KeyCode.S, Key.S) || Pressed(KeyCode.DownArrow, Key.DownArrow)) &&
                TryGetFirstConsumableIndex(out int firstIndex))
            {
                SetConsumableNavigation(true, firstIndex);
                UpdateInventoryNavigationVisuals();
            }
            return;
        }

        if (Pressed(KeyCode.W, Key.W) || Pressed(KeyCode.UpArrow, Key.UpArrow))
        {
            SetConsumableNavigation(false, -1);
            UpdateInventoryNavigationVisuals();
            return;
        }

        if (Pressed(KeyCode.A, Key.A) || Pressed(KeyCode.LeftArrow, Key.LeftArrow))
            MoveConsumableNavigation(-1);
        else if (Pressed(KeyCode.D, Key.D) || Pressed(KeyCode.RightArrow, Key.RightArrow))
            MoveConsumableNavigation(1);

        if (Pressed(KeyCode.Space, Key.Space))
            UseSelectedConsumable();
    }

    void MoveConsumableNavigation(int direction)
    {
        List<int> indices = GetConsumableInventoryIndices();
        if (indices.Count == 0)
        {
            SetConsumableNavigation(false, -1);
            UpdateInventoryNavigationVisuals();
            return;
        }

        int current = shopState.consumableNavigationIndex.Value;
        int position = indices.IndexOf(current);
        if (position < 0)
            position = 0;
        else
        {
            position += direction;
            position = wrapKeyboardNavigation
                ? (position % indices.Count + indices.Count) % indices.Count
                : Mathf.Clamp(position, 0, indices.Count - 1);
        }

        SetConsumableNavigation(true, indices[position]);
        UpdateInventoryNavigationVisuals();
    }

    void UseSelectedConsumable()
    {
        int index = shopState != null ? shopState.consumableNavigationIndex.Value : -1;
        List<BB_ShopState.ShopItemSlot> inventory = shopState != null
            ? shopState.inventorySlots.Value
            : null;
        if (inventory == null || index < 0 || index >= inventory.Count)
        {
            SendConsumableFeedback("No consumable selected.");
            return;
        }

        BB_ShopState.ShopItemSlot slot = inventory[index];
        GameplayItemDefinition definition = slot != null ? slot.definition : null;
        if (!definition || definition.Category != GameplayItemCategory.Consumable ||
            definition.Effect == GameplayItemEffect.None)
        {
            SendConsumableFeedback("That item cannot be consumed.");
            return;
        }

        if (definition.Effect == GameplayItemEffect.CreditCard)
        {
            int currency = ConsumableRules.PositiveOrDefault(definition.ConsumableValue, 5);
            int priceIncrease = ConsumableRules.PositiveOrDefault(
                definition.ConsumableSecondaryValue, 1);
            using (gameState.Scope(this))
                gameState.currentCurrency.Value += currency;
            pendingShopPriceModifier += priceIncrease;
        }

        var active = shopState.activeConsumables.Value != null
            ? new List<BB_ShopState.ShopItemSlot>(shopState.activeConsumables.Value)
            : new List<BB_ShopState.ShopItemSlot>();
        active.Add(slot);

        var updatedInventory = new List<BB_ShopState.ShopItemSlot>(inventory);
        updatedInventory[index] = null;
        DestroyInventoryVisual(index);

        using (shopState.Scope(this))
        {
            shopState.inventorySlots.Value = updatedInventory;
            shopState.activeConsumables.Value = active;
            shopState.consumableUsed.Invoke(slot, this);
        }

        SendConsumableFeedback(GetConsumableUseMessage(definition));

        List<int> remaining = GetConsumableInventoryIndices(updatedInventory);
        if (remaining.Count == 0)
            SetConsumableNavigation(false, -1);
        else
        {
            int next = remaining[0];
            for (int i = 0; i < remaining.Count; i++)
            {
                if (remaining[i] > index)
                {
                    next = remaining[i];
                    break;
                }
            }
            SetConsumableNavigation(true, next);
        }
        UpdateInventoryNavigationVisuals();
    }

    string GetConsumableUseMessage(GameplayItemDefinition definition)
    {
        if (!definition)
            return "Consumable used.";

        switch (definition.Effect)
        {
            case GameplayItemEffect.Earbud:
                return "Earbud used. Opponent's planned dice are now shown in the HUD.";
            case GameplayItemEffect.CreditCard:
                int currency = ConsumableRules.PositiveOrDefault(definition.ConsumableValue, 5);
                int priceIncrease = ConsumableRules.PositiveOrDefault(
                    definition.ConsumableSecondaryValue, 1);
                return $"Credit Card used: +{currency} cigarettes; next shop prices +{priceIncrease}.";
            default:
                return $"Used {definition.DisplayName}.";
        }
    }

    void SendConsumableFeedback(string message)
    {
        if (shopState == null)
            return;
        using (shopState.Scope(this))
            shopState.consumableFeedback.Invoke(message, this);
    }

    void SetConsumableNavigation(bool active, int inventoryIndex)
    {
        if (shopState == null)
            return;
        using (shopState.Scope(this))
        {
            shopState.consumableNavigationActive.Value = active;
            shopState.consumableNavigationIndex.Value = active ? inventoryIndex : -1;
        }
    }

    bool TryGetFirstConsumableIndex(out int index)
    {
        List<int> indices = GetConsumableInventoryIndices();
        index = indices.Count > 0 ? indices[0] : -1;
        return index >= 0;
    }

    List<int> GetConsumableInventoryIndices()
    {
        return GetConsumableInventoryIndices(shopState != null ? shopState.inventorySlots.Value : null);
    }

    static List<int> GetConsumableInventoryIndices(List<BB_ShopState.ShopItemSlot> inventory)
    {
        var indices = new List<int>();
        if (inventory == null)
            return indices;

        for (int i = 0; i < inventory.Count; i++)
        {
            GameplayItemDefinition definition = inventory[i] != null ? inventory[i].definition : null;
            if (definition && definition.Category == GameplayItemCategory.Consumable)
                indices.Add(i);
        }
        return indices;
    }

    void ActivatePendingShopPriceModifier()
    {
        activeShopPriceModifier = Mathf.Max(0, pendingShopPriceModifier);
        pendingShopPriceModifier = 0;
    }

    void MoveHorizontalNavigation(int direction)
    {
        int itemCount = GetShopSlotCapacity();
        int current = GetNavigationIndex();
        bool itemRow = current >= 0 && current < itemCount;
        if (!itemRow)
            return;

        int rowStart = 0;
        int rowCount = itemCount;
        if (rowCount <= 0)
            return;

        if (current < rowStart || current >= rowStart + rowCount)
        {
            SetNavigationIndex(FindFirstNavigableEntry());
            return;
        }

        int candidate = current;
        for (int step = 0; step < rowCount; step++)
        {
            candidate += direction;
            if (wrapKeyboardNavigation)
                candidate = rowStart + (candidate - rowStart + rowCount) % rowCount;
            else if (candidate < rowStart || candidate >= rowStart + rowCount)
                return;

            if (IsNavigationEntryAvailable(candidate))
            {
                SetNavigationIndex(candidate);
                return;
            }
        }
    }

    void MoveVerticalNavigation(int direction)
    {
        int itemCount = GetShopSlotCapacity();
        int current = GetNavigationIndex();
        if (itemCount <= 0 || current < 0)
            return;

        int refreshIndex = itemCount;
        int continueIndex = itemCount + 1;

        // Scene layout is vertical: Continue, Refresh, then the physical item row.
        if (current < itemCount && direction < 0)
        {
            SetNavigationIndex(refreshIndex);
        }
        else if (current == refreshIndex)
        {
            if (direction < 0)
                SetNavigationIndex(continueIndex);
            else
                RestoreLastItemSelection();
        }
        else if (current == continueIndex && direction > 0)
        {
            SetNavigationIndex(refreshIndex);
        }
    }

    void RestoreLastItemSelection()
    {
        int target = IsNavigationEntryAvailable(lastItemNavigationIndex)
            ? lastItemNavigationIndex
            : FindFirstNavigableItem();
        if (target >= 0)
            SetNavigationIndex(target);
    }

    int FindFirstNavigableItem()
    {
        int itemCount = GetShopSlotCapacity();
        for (int i = 0; i < itemCount; i++)
        {
            if (IsNavigationEntryAvailable(i))
                return i;
        }
        return -1;
    }

    void ActivateNavigationSelection()
    {
        int index = GetNavigationIndex();
        int itemCount = GetShopSlotCapacity();
        if (index >= 0 && index < itemCount)
        {
            PurchaseSlot(index, index);
            return;
        }

        if (index == itemCount)
        {
            OnRefreshRequested();
            return;
        }

        if (index == itemCount + 1)
            CloseShopAndContinue();
    }

    int GetShopSlotCapacity()
    {
        int count = shopSlotAnchors != null ? shopSlotAnchors.Length : 0;
        if (purchaseButtons != null)
            count = Mathf.Max(count, purchaseButtons.Length);
        if (shopState != null && shopState.shopSlots.Value != null)
            count = Mathf.Max(count, shopState.shopSlots.Value.Count);
        return count;
    }

    int GetNavigationEntryCount() => GetShopSlotCapacity() + 2;

    bool IsNavigationEntryAvailable(int index)
    {
        int itemCount = GetShopSlotCapacity();
        if (index < 0 || index >= itemCount + 2)
            return false;
        if (index >= itemCount)
            return true;

        var slots = shopState != null ? shopState.shopSlots.Value : null;
        return slots != null && index < slots.Count && slots[index] != null && slots[index].definition;
    }

    int FindFirstNavigableEntry()
    {
        int count = GetNavigationEntryCount();
        for (int i = 0; i < count; i++)
        {
            if (IsNavigationEntryAvailable(i))
                return i;
        }
        return -1;
    }

    void EnsureNavigationSelectionValid(int direction)
    {
        if (gameState == null || gameState.matchState.Value != MatchState.Shopping)
            return;

        int current = GetNavigationIndex();
        if (IsNavigationEntryAvailable(current))
        {
            UpdateNavigationVisuals();
            return;
        }

        int count = GetNavigationEntryCount();
        int candidate = Mathf.Clamp(current, 0, Mathf.Max(0, count - 1));
        for (int step = 0; step < count; step++)
        {
            candidate = (candidate + direction + count) % count;
            if (IsNavigationEntryAvailable(candidate))
            {
                SetNavigationIndex(candidate);
                return;
            }
        }

        SetNavigationIndex(-1);
    }

    int GetNavigationIndex()
    {
        return shopState != null ? shopState.navigationIndex.Value : -1;
    }

    void SetNavigationIndex(int index)
    {
        if (shopState == null)
            return;

        if (shopState.navigationIndex.Value != index)
        {
            using (shopState.Scope(this))
                shopState.navigationIndex.Value = index;
        }

        int itemCount = GetShopSlotCapacity();
        if (index >= 0 && index < itemCount)
            lastItemNavigationIndex = index;
        UpdateNavigationVisuals();
    }

    void UpdateNavigationVisuals()
    {
        int activeIndex = GetNavigationIndex();
        bool shopping = gameState != null && gameState.matchState.Value == MatchState.Shopping;
        for (int i = 0; i < shopSpawned.Count; i++)
        {
            GameObject item = shopSpawned[i];
            if (!item)
                continue;

            bool selected = shopping && !shoppingInspectionActive && i == activeIndex;
            if (i < shopSpawnedBasePositions.Count)
                item.transform.position = shopSpawnedBasePositions[i] +
                                          (selected ? Vector3.up * selectedItemLift : Vector3.zero);
            if (i < shopSpawnedBaseScales.Count)
                item.transform.localScale = shopSpawnedBaseScales[i] *
                                            (selected ? selectedItemScale : 1f);
            if (i < shopSelectionHighlights.Count && shopSelectionHighlights[i])
                shopSelectionHighlights[i].enabled = selected;
        }

        int itemCount = GetShopSlotCapacity();
        if (refreshButton)
            refreshButton.transform.localScale = refreshButtonBaseScale *
                                                 (shopping && !shoppingInspectionActive && activeIndex == itemCount ? selectedActionScale : 1f);
        if (continueButton)
            continueButton.transform.localScale = continueButtonBaseScale *
                                                  (shopping && !shoppingInspectionActive && activeIndex == itemCount + 1 ? selectedActionScale : 1f);

        if (shopNavigationHintText)
        {
            shopNavigationHintText.gameObject.SetActive(shopping);
            shopNavigationHintText.text = shoppingInspectionActive
                ? "V: return to shop"
                : "A/D: browse items    W/S: browse actions    Space: select    V: inspect dice/inventory";
        }
    }

    static bool Pressed(KeyCode legacyKey, Key newKey)
    {
#if ENABLE_INPUT_SYSTEM
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null)
        {
            var control = keyboard[newKey];
            if (control != null && control.wasPressedThisFrame)
                return true;
        }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(legacyKey))
            return true;
#endif
        return false;
    }

    void SpawnShopVisual(int index, BB_ShopState.ShopItemSlot slot)
    {
        var prefab = slot != null && slot.definition ? slot.definition.VisualPrefab : null;
        if (!prefab)
            return;

        var parent = shopItemsParent ? shopItemsParent : null;
        var go = GameObject.Instantiate(prefab, slot.position, Quaternion.identity, parent);
        EnsureListSize(shopSpawned, index + 1);
        EnsureListSize(shopSpawnedBasePositions, index + 1);
        EnsureListSize(shopSpawnedBaseScales, index + 1);
        EnsureListSize(shopSelectionHighlights, index + 1);
        shopSpawned[index] = go;
        shopSpawnedBasePositions[index] = go.transform.position;
        shopSpawnedBaseScales[index] = go.transform.localScale;
        shopSelectionHighlights[index] = CreateItemSelectionHighlight(go);
        UpdateNavigationVisuals();
    }

    void SpawnInventoryVisual(int index, BB_ShopState.ShopItemSlot slot)
    {
        var prefab = slot != null && slot.definition ? slot.definition.VisualPrefab : null;
        if (!prefab)
            return;

        var parent = inventoryItemsParent ? inventoryItemsParent : null;
        var go = GameObject.Instantiate(prefab, slot.position, Quaternion.identity, parent);
        EnsureListSize(inventorySpawned, index + 1);
        EnsureListSize(inventorySpawnedBasePositions, index + 1);
        EnsureListSize(inventorySpawnedBaseScales, index + 1);
        EnsureListSize(inventorySelectionHighlights, index + 1);
        // Destroy any previous instance in that slot
        if (inventorySpawned[index])
            GameObject.Destroy(inventorySpawned[index]);
        inventorySpawned[index] = go;
        inventorySpawnedBasePositions[index] = go.transform.position;
        inventorySpawnedBaseScales[index] = go.transform.localScale;
        inventorySelectionHighlights[index] = CreateItemSelectionHighlight(go);
        UpdateInventoryNavigationVisuals();
    }

    void ClearShopVisuals()
    {
        for (int i = 0; i < shopSpawned.Count; i++)
        {
            if (shopSpawned[i])
                GameObject.Destroy(shopSpawned[i]);
        }
        shopSpawned.Clear();
        shopSpawnedBasePositions.Clear();
        shopSpawnedBaseScales.Clear();
        shopSelectionHighlights.Clear();
    }

    void ClearInventoryVisuals()
    {
        for (int i = 0; i < inventorySpawned.Count; i++)
        {
            if (inventorySpawned[i])
                GameObject.Destroy(inventorySpawned[i]);
        }
        inventorySpawned.Clear();
        inventorySpawnedBasePositions.Clear();
        inventorySpawnedBaseScales.Clear();
        inventorySelectionHighlights.Clear();
    }

    void DestroyInventoryVisual(int index)
    {
        if (index < 0 || index >= inventorySpawned.Count)
            return;
        if (inventorySpawned[index])
            GameObject.Destroy(inventorySpawned[index]);
        inventorySpawned[index] = null;
        if (index < inventorySelectionHighlights.Count)
            inventorySelectionHighlights[index] = null;
    }

    void UpdateInventoryNavigationVisuals()
    {
        bool active = shopState != null && shopState.consumableNavigationActive.Value &&
                      gameState != null && gameState.matchState.Value == MatchState.RoundDeclaration;
        int selectedIndex = active ? shopState.consumableNavigationIndex.Value : -1;

        for (int i = 0; i < inventorySpawned.Count; i++)
        {
            GameObject item = inventorySpawned[i];
            if (!item)
                continue;

            bool selected = i == selectedIndex;
            if (i < inventorySpawnedBasePositions.Count)
                item.transform.position = inventorySpawnedBasePositions[i] +
                                          (selected ? Vector3.up * selectedItemLift : Vector3.zero);
            if (i < inventorySpawnedBaseScales.Count)
                item.transform.localScale = inventorySpawnedBaseScales[i] *
                                            (selected ? selectedItemScale : 1f);
            if (i < inventorySelectionHighlights.Count && inventorySelectionHighlights[i])
                inventorySelectionHighlights[i].enabled = selected;
        }
    }

    void DestroyShopVisual(int index)
    {
        if (index < 0 || index >= shopSpawned.Count)
            return;

        if (shopSpawned[index])
            GameObject.Destroy(shopSpawned[index]);
        shopSpawned[index] = null;
        if (index < shopSelectionHighlights.Count)
            shopSelectionHighlights[index] = null;
    }

    void EnsureListSize(List<GameObject> list, int size)
    {
        while (list.Count < size)
            list.Add(null);
    }

    static void EnsureListSize(List<Vector3> list, int size)
    {
        while (list.Count < size)
            list.Add(Vector3.zero);
    }

    static void EnsureListSize(List<Renderer> list, int size)
    {
        while (list.Count < size)
            list.Add(null);
    }

    Renderer CreateItemSelectionHighlight(GameObject item)
    {
        if (!item || !itemSelectionMaterial)
            return null;

        MeshFilter sourceFilter = item.GetComponent<MeshFilter>();
        MeshRenderer sourceRenderer = item.GetComponent<MeshRenderer>();
        if (!sourceFilter || !sourceFilter.sharedMesh || !sourceRenderer)
            return null;

        var highlightObject = new GameObject("SelectionOutline");
        int overlayLayer = LayerMask.NameToLayer("dice-outline");
        highlightObject.layer = overlayLayer >= 0 ? overlayLayer : item.layer;
        Transform highlightTransform = highlightObject.transform;
        highlightTransform.SetParent(item.transform, false);
        highlightTransform.localPosition = Vector3.zero;
        highlightTransform.localRotation = Quaternion.identity;
        highlightTransform.localScale = Vector3.one * itemSelectionOutlineScale;

        var filter = highlightObject.AddComponent<MeshFilter>();
        filter.sharedMesh = sourceFilter.sharedMesh;

        var renderer = highlightObject.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = itemSelectionMaterial;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
        renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        renderer.enabled = false;
        return renderer;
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

    void BeginDieUpgradeSelection(int shopIndex, BB_ShopState.ShopItemSlot slot)
    {
        if (slot == null || !slot.definition || slot.definition.DieUpgradeType == DieUpgradeType.None)
        {
            RejectPurchase("This die upgrade is not configured.");
            return;
        }

        int price = Mathf.Max(0, slot.price);
        if (gameState != null && gameState.currentCurrency.Value < price)
        {
            RejectPurchase("Not enough cigarettes.");
            return;
        }

        if (IsDieUpgradeSelectionActive())
        {
            RejectPurchase("Finish or cancel the current die upgrade first.");
            return;
        }

        if (cameraState != null)
        {
            cameraStateBeforeUpgradeSelection = cameraState.cameraState.Value;
            hasCameraStateBeforeUpgradeSelection = true;
            using (cameraState.Scope(this))
                cameraState.cameraState.Value = CameraState.LockedOnDiceRoll;
        }

        SetPendingUpgradeIndex(shopIndex);
        dieUpgradeSelectionFeedback = null;
        if (dieUpgradeSelectionText)
        {
            dieUpgradeSelectionText.gameObject.SetActive(true);
            dieUpgradeSelectionText.text =
                $"Choose a die for {slot.definition.DisplayName}\nA/D: move  Enter/Space: apply  Esc: cancel";
        }
        UpdateShopControls();
    }

    void OnDieUpgradeTargetRequested(BaseDie target)
    {
        int index = GetPendingUpgradeIndex();
        var slots = shopState != null ? shopState.shopSlots.Value : null;
        if (index < 0 || slots == null || index >= slots.Count)
            return;

        var slot = slots[index];
        var definition = slot != null ? slot.definition : null;
        if (!target || !definition || definition.Category != GameplayItemCategory.DieUpgrade)
        {
            RejectUpgradeTarget("Choose a valid die.");
            return;
        }

        var upgrade = target.GetComponent<DieUpgradeState>();
        if (upgrade && upgrade.IsUpgraded)
        {
            RejectUpgradeTarget("That die is already upgraded.");
            return;
        }

        int price = Mathf.Max(0, slot.price);
        if (gameState != null && gameState.currentCurrency.Value < price)
        {
            RejectUpgradeTarget("Not enough cigarettes.");
            return;
        }

        if (!upgrade)
            upgrade = target.gameObject.AddComponent<DieUpgradeState>();
        if (!upgrade.TryApply(definition, target.SideCount))
        {
            RejectUpgradeTarget("That upgrade cannot be applied to this die.");
            return;
        }

        if (!TrySpendCurrency(price))
        {
            RejectPurchase("Not enough cigarettes.");
            Destroy(upgrade);
            return;
        }

        target.gameObject.name = $"{WithoutCloneSuffix(target.gameObject.name)} [{definition.DisplayName}]";
        slots[index] = null;
        DestroyShopVisual(index);
        using (shopState.Scope(this))
        {
            shopState.shopSlots.Value = slots;
            shopState.itemPurchased.Invoke(slot, this);
        }

        if (upgrade.Type == DieUpgradeType.Brushed && upgrade.AffectedSides.Count > 0)
            SendConsumableFeedback($"{definition.DisplayName} applied: face {upgrade.AffectedSides[0]} was erased.");

        ClearPendingDieUpgrade(true);
        UpdateShopControls();
    }

    void OnDieUpgradeCancelRequested()
    {
        ClearPendingDieUpgrade(true);
        UpdateShopControls();
    }

    bool IsDieUpgradeSelectionActive() => GetPendingUpgradeIndex() >= 0;

    int GetPendingUpgradeIndex()
    {
        return shopState != null ? shopState.pendingDieUpgradeShopIndex.Value : -1;
    }

    void SetPendingUpgradeIndex(int index)
    {
        if (shopState == null)
            return;
        using (shopState.Scope(this))
            shopState.pendingDieUpgradeShopIndex.Value = index;
    }

    void ClearPendingDieUpgrade(bool restoreCamera)
    {
        if (shopState != null)
            SetPendingUpgradeIndex(-1);

        if (dieUpgradeSelectionText)
            dieUpgradeSelectionText.gameObject.SetActive(false);

        if (restoreCamera && hasCameraStateBeforeUpgradeSelection && cameraState != null &&
            gameState != null && gameState.matchState.Value == MatchState.Shopping)
        {
            using (cameraState.Scope(this))
                cameraState.cameraState.Value = cameraStateBeforeUpgradeSelection;
        }

        hasCameraStateBeforeUpgradeSelection = false;
        dieUpgradeSelectionFeedback = null;
    }

    void RejectUpgradeTarget(string reason)
    {
        dieUpgradeSelectionFeedback = reason;
        RejectPurchase(reason);
        if (dieUpgradeSelectionText)
            dieUpgradeSelectionText.text = $"{reason}\nA/D: move  Enter/Space: apply  Esc: cancel";
        UpdateShopControls();
    }

    static string WithoutCloneSuffix(string objectName)
    {
        const string suffix = "(Clone)";
        if (string.IsNullOrEmpty(objectName))
            return "Die";
        int suffixIndex = objectName.IndexOf(suffix, System.StringComparison.Ordinal);
        return suffixIndex >= 0 ? objectName.Remove(suffixIndex, suffix.Length).Trim() : objectName;
    }

    void UpdateShopControls()
    {
        bool shopping = gameState != null && gameState.matchState.Value == MatchState.Shopping;
        bool choosingUpgradeTarget = IsDieUpgradeSelectionActive();
        int currency = gameState != null ? gameState.currentCurrency.Value : 0;

        if (refreshButton)
        {
            refreshButton.SetActive(shopping);
            var refreshUiButton = refreshButton.GetComponent<Button>();
            if (refreshUiButton)
            {
                refreshUiButton.enabled = allowMouseControls;
                refreshUiButton.interactable = shopping && !choosingUpgradeTarget && currency >= GetRefreshCost();
            }
        }

        if (continueButton)
        {
            continueButton.SetActive(shopping);
            var continueUiButton = continueButton.GetComponent<Button>();
            if (continueUiButton)
                continueUiButton.enabled = allowMouseControls;
        }

        var slots = shopState != null ? shopState.shopSlots.Value : null;

        if (purchaseButtons == null)
            return;

        for (int i = 0; i < purchaseButtons.Length; i++)
        {
            var go = purchaseButtons[i];
            if (!go)
                continue;

            go.SetActive(shopping && showLegacyPurchaseButtons);

            bool hasSlot = slots != null && i >= 0 && i < slots.Count && slots[i] != null && slots[i].definition && slots[i].definition.VisualPrefab;
            int price = hasSlot ? Mathf.Max(0, slots[i].price) : 0;

            var label = go.GetComponentInChildren<TMP_Text>(true);
            if (label)
            {
                label.enableAutoSizing = true;
                label.fontSizeMin = 10f;
                label.fontSizeMax = 20f;
                label.text = choosingUpgradeTarget && i == GetPendingUpgradeIndex()
                    ? string.IsNullOrEmpty(dieUpgradeSelectionFeedback)
                        ? "Choose die: A/D + Enter\nEsc: cancel"
                        : $"{dieUpgradeSelectionFeedback}\nA/D: move  Esc: cancel"
                    : hasSlot ? $"{GetSlotDisplayName(slots[i])} [{price}]" : "Sold";
            }

            var button = go.GetComponent<Button>();
            if (!button)
                continue;

            button.enabled = allowMouseControls;
            bool hasInventorySpace = !hasSlot || CanAddToInventory(slots[i], shopState.inventorySlots.Value, out _);
            button.interactable = shopping && !choosingUpgradeTarget && hasSlot && hasInventorySpace && currency >= price;
        }


        UpdateNavigationVisuals();
    }

    void OnDestroy()
    {
        if (shopState != null)
        {
            shopState.refreshRequest.RemoveListener(OnRefreshRequested);
            shopState.moveRequest.RemoveListener(OnMoveRequested);
            shopState.dieUpgradeTargetRequest.RemoveListener(OnDieUpgradeTargetRequested);
            shopState.dieUpgradeCancelRequest.RemoveListener(OnDieUpgradeCancelRequested);
            shopState.shopSlots.RemoveListener(OnShopSlotsChanged);
        }
        if (gameState != null)
            gameState.matchState.RemoveListener(OnMatchStateChanged);
        if (gameEvents != null)
        {
            gameEvents.runStarted.RemoveListener(OnRunStarted);
            gameEvents.shopOpenRequest.RemoveListener(OnShopOpenRequested);
            gameEvents.shopCloseRequest.RemoveListener(OnShopCloseRequested);
        }
    }

    static string GetSlotDisplayName(BB_ShopState.ShopItemSlot slot)
    {
        if (slot.definition)
            return slot.definition.DisplayName;
        return string.IsNullOrWhiteSpace(slot.itemId) ? "Item" : slot.itemId;
    }
}
