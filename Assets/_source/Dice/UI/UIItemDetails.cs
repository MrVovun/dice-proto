using System.Collections;
using System.Collections.Generic;
using BlackboardSource;
using TMPro;
using UnityEngine;

/// <summary>
/// Fills a scene-authored item details panel for any shop item and displays
/// purchase/rejection feedback. This component never creates UI at runtime.
/// </summary>
public sealed class UIItemDetails : MonoBehaviour
{
    [Header("Data")]
    [SerializeField] BB_ShopState shopState;

    [Header("Details UI")]
    [Tooltip("Optional child root. Keep the GameObject containing this component active.")]
    [SerializeField] GameObject detailsRoot;
    [SerializeField] TMP_Text itemNameText;
    [SerializeField] TMP_Text descriptionText;
    [SerializeField] TMP_Text categoryText;
    [SerializeField] TMP_Text rarityText;
    [SerializeField] TMP_Text priceText;

    [Header("Confirmation UI")]
    [SerializeField] GameObject confirmationRoot;
    [SerializeField] TMP_Text confirmationText;
    [Min(0f), SerializeField] float confirmationDuration = 2.5f;
    [Tooltip("{0} is replaced with the purchased item's display name.")]
    [SerializeField] string purchaseMessageFormat = "Purchased {0}.";
    [Tooltip("{0} is replaced with the shop's rejection reason.")]
    [SerializeField] string rejectionMessageFormat = "{0}";

    [Header("Behaviour")]
    [Tooltip("Automatically show the first available shop item after each refresh.")]
    [SerializeField] bool showFirstAvailableItem = true;

    bool subscribed;
    int displayedSlot = -1;
    Coroutine confirmationRoutine;

    void Awake()
    {
        SetConfirmationVisible(false);
        TryBind();
    }

    void Start()
    {
        TryBind();
        if (shopState)
            OnNavigationChanged(shopState.navigationIndex.Value);
    }

    void Update()
    {
        if (!subscribed)
            TryBind();
    }

    void OnDestroy()
    {
        if (!subscribed || !shopState)
            return;

        shopState.shopSlots.RemoveListener(OnShopSlotsChanged);
        shopState.navigationIndex.RemoveListener(OnNavigationChanged);
        shopState.inventorySlots.RemoveListener(OnInventorySlotsChanged);
        shopState.consumableNavigationActive.RemoveListener(OnConsumableNavigationChanged);
        shopState.consumableNavigationIndex.RemoveListener(OnConsumableNavigationIndexChanged);
        shopState.itemPurchased.RemoveListener(OnItemPurchased);
        shopState.purchaseRejected.RemoveListener(OnPurchaseRejected);
        shopState.consumableFeedback.RemoveListener(OnConsumableFeedback);
    }

    void TryBind()
    {
        if (subscribed)
            return;

        shopState = ResolveRuntime(shopState);
        if (!shopState)
            return;

        shopState.shopSlots.AddListener(OnShopSlotsChanged);
        shopState.navigationIndex.AddListener(OnNavigationChanged);
        shopState.inventorySlots.AddListener(OnInventorySlotsChanged);
        shopState.consumableNavigationActive.AddListener(OnConsumableNavigationChanged);
        shopState.consumableNavigationIndex.AddListener(OnConsumableNavigationIndexChanged);
        shopState.itemPurchased.AddListener(OnItemPurchased);
        shopState.purchaseRejected.AddListener(OnPurchaseRejected);
        shopState.consumableFeedback.AddListener(OnConsumableFeedback);
        subscribed = true;
        RefreshDisplayedItem();
    }

    static BB_ShopState ResolveRuntime(BB_ShopState assigned)
    {
        if (BlackboardManager.Instance == null)
            return assigned && assigned.IsRuntime ? assigned : null;

        if (assigned)
        {
            var runtime = BlackboardManager.Instance.GetBlackboard(assigned) as BB_ShopState;
            if (runtime)
                return runtime;
        }

        return BlackboardManager.Instance.GetBlackboard(DiceBlackboards.ShopState) as BB_ShopState;
    }

    void OnShopSlotsChanged(List<BB_ShopState.ShopItemSlot> _)
    {
        if (shopState && shopState.navigationIndex.Value >= 0)
            OnNavigationChanged(shopState.navigationIndex.Value);
        else
            RefreshDisplayedItem();
    }

    void OnNavigationChanged(int index)
    {
        if (shopState && shopState.consumableNavigationActive.Value)
            return;

        List<BB_ShopState.ShopItemSlot> slots = shopState ? shopState.shopSlots.Value : null;
        if (slots != null && index >= 0 && index < slots.Count)
            ShowShopSlot(index);
        else
            ClearDetails();
    }

    void OnInventorySlotsChanged(List<BB_ShopState.ShopItemSlot> _)
    {
        if (shopState && shopState.consumableNavigationActive.Value)
            ShowFocusedConsumable();
    }

    void OnConsumableNavigationChanged(bool active)
    {
        if (active)
            ShowFocusedConsumable();
        else if (shopState)
            OnNavigationChanged(shopState.navigationIndex.Value);
        else
            ClearDetails();
    }

    void OnConsumableNavigationIndexChanged(int index)
    {
        if (shopState && shopState.consumableNavigationActive.Value)
            ShowFocusedConsumable();
    }

    void ShowFocusedConsumable()
    {
        int index = shopState ? shopState.consumableNavigationIndex.Value : -1;
        List<BB_ShopState.ShopItemSlot> inventory = shopState ? shopState.inventorySlots.Value : null;
        if (TryGetSlot(inventory, index, out BB_ShopState.ShopItemSlot slot) &&
            slot.definition.Category == GameplayItemCategory.Consumable)
        {
            displayedSlot = -1;
            Fill(slot, false);
        }
        else
        {
            ClearDetails();
        }
    }

    void RefreshDisplayedItem()
    {
        List<BB_ShopState.ShopItemSlot> slots = shopState ? shopState.shopSlots.Value : null;
        if (TryGetSlot(slots, displayedSlot, out BB_ShopState.ShopItemSlot current))
        {
            Fill(current);
            return;
        }

        if (showFirstAvailableItem && slots != null)
        {
            for (int i = 0; i < slots.Count; i++)
            {
                if (!TryGetSlot(slots, i, out BB_ShopState.ShopItemSlot first))
                    continue;

                displayedSlot = i;
                Fill(first);
                return;
            }
        }

        ClearDetails();
    }

    static bool TryGetSlot(
        List<BB_ShopState.ShopItemSlot> slots,
        int index,
        out BB_ShopState.ShopItemSlot slot)
    {
        slot = null;
        if (slots == null || index < 0 || index >= slots.Count)
            return false;

        slot = slots[index];
        return slot != null && slot.definition;
    }

    /// <summary>Shows one zero-based shop slot. Suitable for EventTrigger Pointer Enter/Select.</summary>
    public void ShowShopSlot(int index)
    {
        displayedSlot = index;
        List<BB_ShopState.ShopItemSlot> slots = shopState ? shopState.shopSlots.Value : null;
        if (TryGetSlot(slots, index, out BB_ShopState.ShopItemSlot slot))
            Fill(slot);
        else
            ClearDetails();
    }

    public void ShowShopSlot0() => ShowShopSlot(0);
    public void ShowShopSlot1() => ShowShopSlot(1);
    public void ShowShopSlot2() => ShowShopSlot(2);

    public void ClearDetails()
    {
        displayedSlot = -1;
        SetText(itemNameText, string.Empty);
        SetText(descriptionText, string.Empty);
        SetText(categoryText, string.Empty);
        SetText(rarityText, string.Empty);
        SetText(priceText, string.Empty);
        // The script must stay active to receive shop events and run feedback timers.
        // If the host itself was assigned as Details Root, clear its contents but do
        // not deactivate it.
        if (detailsRoot && detailsRoot != gameObject)
            detailsRoot.SetActive(false);
    }

    void Fill(BB_ShopState.ShopItemSlot slot, bool showPrice = true)
    {
        GameplayItemDefinition definition = slot != null ? slot.definition : null;
        if (!definition)
        {
            ClearDetails();
            return;
        }

        if (detailsRoot)
            detailsRoot.SetActive(true);
        SetText(itemNameText, definition.DisplayName);
        SetText(descriptionText, definition.Description);
        SetText(categoryText, Nicify(definition.Category.ToString()));
        SetText(rarityText, definition.Rarity.ToString());
        SetText(priceText, showPrice ? Mathf.Max(0, slot.price).ToString() : string.Empty);
    }

    void OnItemPurchased(BB_ShopState.ShopItemSlot slot)
    {
        string itemName = slot != null && slot.definition ? slot.definition.DisplayName : "item";
        ShowConfirmation(FormatMessage(purchaseMessageFormat, itemName));
    }

    void OnPurchaseRejected(string reason)
    {
        ShowConfirmation(FormatMessage(rejectionMessageFormat, reason));
    }

    void OnConsumableFeedback(string message)
    {
        ShowConfirmation(message);
    }

    public void ShowConfirmation(string message)
    {
        if (!gameObject.activeSelf)
            gameObject.SetActive(true);

        if (confirmationRoutine != null)
            StopCoroutine(confirmationRoutine);

        SetText(confirmationText, message);
        SetConfirmationVisible(true);
        if (!isActiveAndEnabled)
        {
            confirmationRoutine = null;
            return;
        }

        confirmationRoutine = StartCoroutine(ShowConfirmationRoutine(message));
    }

    IEnumerator ShowConfirmationRoutine(string message)
    {
        SetText(confirmationText, message);
        SetConfirmationVisible(true);

        if (confirmationDuration > 0f)
            yield return new WaitForSecondsRealtime(confirmationDuration);

        SetConfirmationVisible(false);
        confirmationRoutine = null;
    }

    void SetConfirmationVisible(bool visible)
    {
        if (confirmationRoot && confirmationRoot != gameObject)
            confirmationRoot.SetActive(visible);
        else if (confirmationText)
        {
            if (confirmationText.gameObject == gameObject)
                confirmationText.enabled = visible;
            else
                confirmationText.gameObject.SetActive(visible);
        }
    }

    static void SetText(TMP_Text target, string value)
    {
        if (target)
            target.text = value ?? string.Empty;
    }

    static string FormatMessage(string format, string value)
    {
        if (string.IsNullOrWhiteSpace(format))
            return value ?? string.Empty;

        try
        {
            return string.Format(format, value ?? string.Empty);
        }
        catch (System.FormatException)
        {
            return format;
        }
    }

    static string Nicify(string value)
    {
        if (string.IsNullOrEmpty(value))
            return string.Empty;

        var result = new System.Text.StringBuilder(value.Length + 4);
        for (int i = 0; i < value.Length; i++)
        {
            char character = value[i];
            if (i > 0 && char.IsUpper(character) && !char.IsUpper(value[i - 1]))
                result.Append(' ');
            result.Append(character);
        }
        return result.ToString();
    }
}
