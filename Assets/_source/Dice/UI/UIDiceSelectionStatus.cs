using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Serialization;
using TMPro;
using BlackboardSource;

/// <summary>
/// Shows current die under cursor and how many dice are selected.
/// </summary>
public class UIDiceSelectionStatus : MonoBehaviour
{
    [SerializeField] PlayerDiceSelectionSystem selection;
    [SerializeField] BB_GameState gameState;
    [SerializeField] BB_GameEvents gameEvents;
    [SerializeField] BB_ShopState shopState;
    [SerializeField] BB_GameRules gameRules;
    [SerializeField] TMP_Text currentDieText;
    [SerializeField] TMP_Text selectedCountText;
    [SerializeField] TMP_Text phaseText;
    [SerializeField] TMP_Text scoreText;
    [SerializeField] TMP_Text rollResultText;
    [SerializeField] TMP_Text currencyText;
    [SerializeField] TMP_Text ownedItemsText;
    [SerializeField] TMP_Text debugHotkeysText;

    [Header("Score Presentation")]
    [Tooltip("Optional parent for fixed-size score popups. Defaults to this component's parent Canvas.")]
    [SerializeField] RectTransform scorePopupRoot;
    [Tooltip("Optional styled TMP template. A readable fallback is created when this is empty.")]
    [SerializeField] TMP_Text scorePopupTemplate;
    [SerializeField, Min(0.1f)] float scorePopupLifetime = 1.65f;
    [SerializeField, Min(0f)] float scorePopupRise = 70f;
    [FormerlySerializedAs("modifierPopupDelay")]
    [Tooltip("Seconds between every die, upgrade, and modifier popup.")]
    [SerializeField, Min(0f)] float scorePopupStepDelay = 0.22f;
    [SerializeField] float scorePopupWorldHeight = 0.35f;
    [SerializeField] Color playerScoreColor = new Color(1f, 0.78f, 0.08f, 1f);
    [SerializeField] Color opponentScoreColor = new Color(1f, 0.3f, 0.25f, 1f);
    [SerializeField] Color modifierScoreColor = new Color(0.35f, 0.95f, 1f, 1f);
    bool gameEventsSubscribed;
    bool shopStateSubscribed;
    List<BB_ShopState.ShopItemSlot> currentInventory;
    readonly List<GameObject> scorePopups = new List<GameObject>();
    Coroutine scorePresentationRoutine;

    const string DebugHotkeys =
        "DEV KEYS  F6 Win round  |  F7 Lose round  |  F8 Win match  |  F10 +25 cigarettes\n" +
        "F9 Emergency Ignore  |  F11 Quick Count  |  F12 Heavy Count  |  1/2/3 Choose table rule";

    void Awake()
    {
        gameState = gameState.runtimeCopy as BB_GameState;
        if (gameEvents)
            gameEvents = gameEvents.runtimeCopy as BB_GameEvents;
        if (shopState)
            shopState = shopState.runtimeCopy as BB_ShopState;
        if (gameRules)
            gameRules = gameRules.runtimeCopy as BB_GameRules;

        if (!gameRules && BlackboardManager.Instance != null)
            gameRules = BlackboardManager.Instance.GetBlackboard(DiceBlackboards.GameRules) as BB_GameRules;

        EnsureStatusTexts();

        if (gameState)
        {
            gameState.matchState.AddListenerAndUpdate(OnMatchStateChanged);
            gameState.playerRoundWins.AddListenerAndUpdate(_ => UpdateScoreText());
            gameState.opponentRoundWins.AddListenerAndUpdate(_ => UpdateScoreText());
            gameState.currentCurrency.AddListenerAndUpdate(_ => UpdateCurrencyText());
            gameState.opponentSelectedDice.AddListener(OnOpponentSelectionChanged);
            gameState.ownedTableRules.AddListenerAndUpdate(_ =>
            {
                UpdateOwnedItemsText();
            });
        }

        TryBindGameEvents();
        TryBindShopState();
    }

    void Start()
    {
        TryBindGameEvents();
        TryBindShopState();
    }

    void Update()
    {
        if (!shopStateSubscribed)
            TryBindShopState();

        if (!selection)
            return;

        var die = selection.CurrentDie;
        if (currentDieText)
            currentDieText.text = die ? GetDieDisplayText(die) : "No Die";
        if (selectedCountText)
        {
            selection.GetAllowedDeclarationRange(out int minimum, out int maximum);
            selectedCountText.text = minimum == 1 && maximum >= 1
                ? $"Selected: {selection.SelectedCount}  |  Allowed: {minimum}-{maximum}"
                : $"Selected: {selection.SelectedCount}";
        }
    }

    void OnMatchStateChanged(MatchState state)
    {
        bool declarationActive = state == MatchState.RoundDeclaration;
        if (currentDieText)
            currentDieText.gameObject.SetActive(declarationActive);
        if (selectedCountText)
            selectedCountText.gameObject.SetActive(declarationActive);

        if (phaseText == null)
            return;

        switch (state)
        {
            case MatchState.RoundDeclaration:
                phaseText.text = $"Round {gameState.currentRound.Value} - Declare dice";
                break;
            case MatchState.RoundDiceRoll:
                phaseText.text = "Rolling...";
                break;
            case MatchState.MatchEnded:
                phaseText.text = gameState.lastMatchResult.Value == Result.Win
                    ? "Match winner: Player"
                    : "Match winner: Opponent";
                break;
            case MatchState.TableRuleSelection:
                phaseText.text = "Choose one table rule";
                break;
        }

    }

    void OnRoundStart(int round)
    {
        if (phaseText)
            phaseText.text = $"Round {round} Start";
    }

    void OnRollResult(BB_GameEvents.RoundResult result)
    {
        if (result == null || rollResultText == null)
            return;

        bool tie = (result.playerBust && result.opponentBust) || result.playerTotal == result.opponentTotal;
        bool playerWinsRound = false;
        if (!tie)
        {
            if (result.playerBust)
                playerWinsRound = false;
            else if (result.opponentBust)
                playerWinsRound = true;
            else
                playerWinsRound = result.playerTotal > result.opponentTotal;
        }

        string playerLine = result.playerBust
            ? $"Player: Bust ({result.playerDiceCount} dice)"
            : $"Player: {result.playerTotal} ({result.playerDiceCount} dice)";

        string opponentLine = result.opponentBust
            ? $"Opponent: Bust ({result.opponentDiceCount} dice)"
            : $"Opponent: {result.opponentTotal} ({result.opponentDiceCount} dice)";

        string winnerLine = tie
            ? "Round winner: Tie"
            : playerWinsRound ? "Round winner: Player" : "Round winner: Opponent";

        rollResultText.text = $"{playerLine} | {opponentLine}\n{winnerLine}";
    }

    void OnRoundScoreReady(BB_GameEvents.RoundResult result)
    {
        OnRollResult(result);
        ClearScorePopups();
        if (result != null && isActiveAndEnabled)
            scorePresentationRoutine = StartCoroutine(PresentScore(result));
    }

    IEnumerator PresentScore(BB_GameEvents.RoundResult result)
    {
        if (result.diceResults != null)
        {
            for (int i = 0; i < result.diceResults.Count; i++)
            {
                BB_GameEvents.DieScoreResult dieResult = result.diceResults[i];
                if (dieResult == null || !dieResult.die)
                    continue;

                SpawnScorePopup(
                    $"+{dieResult.resolvedValue}",
                    dieResult.die,
                    dieResult.isPlayer,
                    dieResult.isPlayer ? playerScoreColor : opponentScoreColor);

                if (scorePopupStepDelay > 0f)
                    yield return new WaitForSecondsRealtime(scorePopupStepDelay);

                if (dieResult.rolledValue != dieResult.resolvedValue)
                {
                    DieUpgradeState upgrade = dieResult.die.GetComponent<DieUpgradeState>();
                    string source = upgrade && upgrade.IsUpgraded ? upgrade.DisplayName : "Modified roll";
                    SpawnScorePopup(
                        $"{source}\n{dieResult.rolledValue} → {dieResult.resolvedValue}",
                        dieResult.die,
                        dieResult.isPlayer,
                        modifierScoreColor,
                        new Vector2(0f, -44f));

                    if (scorePopupStepDelay > 0f)
                        yield return new WaitForSecondsRealtime(scorePopupStepDelay);
                }
            }
        }

        if (result.scoreContributions != null)
        {
            for (int i = 0; i < result.scoreContributions.Count; i++)
            {
                BB_GameEvents.ScoreContribution contribution = result.scoreContributions[i];
                if (contribution == null || contribution.amount == 0)
                    continue;
                if ((contribution.isPlayer && result.playerBust) ||
                    (!contribution.isPlayer && result.opponentBust))
                    continue;

                BaseDie anchor = contribution.anchorDie
                    ? contribution.anchorDie
                    : FindScoreAnchor(result, contribution.isPlayer);
                SpawnScorePopup(
                    $"{FormatSigned(contribution.amount)}\n{contribution.source}",
                    anchor,
                    contribution.isPlayer,
                    modifierScoreColor,
                    new Vector2(0f, -50f));

                if (scorePopupStepDelay > 0f)
                    yield return new WaitForSecondsRealtime(scorePopupStepDelay);
            }
        }

        scorePresentationRoutine = null;
    }

    void SpawnScorePopup(
        string value,
        BaseDie anchor,
        bool isPlayer,
        Color color,
        Vector2 offset = default)
    {
        RectTransform root = ResolveScorePopupRoot();
        if (!root)
            return;

        TMP_Text popup;
        if (scorePopupTemplate)
        {
            popup = Instantiate(scorePopupTemplate, root);
            popup.gameObject.SetActive(true);
        }
        else
        {
            var popupObject = new GameObject("Score Popup", typeof(RectTransform), typeof(TextMeshProUGUI));
            popupObject.transform.SetParent(root, false);
            popup = popupObject.GetComponent<TextMeshProUGUI>();
            popup.fontSize = currentDieText ? Mathf.Max(34f, currentDieText.fontSize * 1.5f) : 42f;
            popup.fontStyle = FontStyles.Bold;
            if (currentDieText && currentDieText.font)
                popup.font = currentDieText.font;
        }

        popup.text = value;
        popup.color = color;
        popup.alignment = TextAlignmentOptions.Center;
        popup.raycastTarget = false;
        var rect = popup.rectTransform;
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = new Vector2(360f, 120f);
        rect.anchoredPosition = GetScorePopupPosition(root, anchor, isPlayer) + offset;
        scorePopups.Add(popup.gameObject);
        StartCoroutine(AnimateScorePopup(popup, rect.anchoredPosition, color));
    }

    IEnumerator AnimateScorePopup(TMP_Text popup, Vector2 start, Color baseColor)
    {
        float elapsed = 0f;
        while (popup && elapsed < scorePopupLifetime)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / scorePopupLifetime);
            popup.rectTransform.anchoredPosition = start + Vector2.up * scorePopupRise * t;
            Color color = baseColor;
            color.a *= 1f - Mathf.SmoothStep(0.55f, 1f, t);
            popup.color = color;
            yield return null;
        }

        if (popup)
        {
            scorePopups.Remove(popup.gameObject);
            Destroy(popup.gameObject);
        }
    }

    RectTransform ResolveScorePopupRoot()
    {
        if (scorePopupRoot)
            return scorePopupRoot;
        Canvas canvas = GetComponentInParent<Canvas>();
        return canvas ? canvas.transform as RectTransform : transform as RectTransform;
    }

    Vector2 GetScorePopupPosition(RectTransform root, BaseDie anchor, bool isPlayer)
    {
        if (anchor && Camera.main)
        {
            Canvas canvas = root.GetComponentInParent<Canvas>();
            Camera uiCamera = canvas && canvas.renderMode != RenderMode.ScreenSpaceOverlay
                ? (canvas.worldCamera ? canvas.worldCamera : Camera.main)
                : null;
            Vector2 screen = Camera.main.WorldToScreenPoint(
                anchor.transform.position + Vector3.up * scorePopupWorldHeight);
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(root, screen, uiCamera, out Vector2 local))
                return local;
        }

        float horizontal = Mathf.Max(220f, root.rect.width * 0.22f);
        return new Vector2(isPlayer ? -horizontal : horizontal, 20f);
    }

    static BaseDie FindScoreAnchor(BB_GameEvents.RoundResult result, bool isPlayer)
    {
        if (result == null || result.diceResults == null)
            return null;
        for (int i = result.diceResults.Count - 1; i >= 0; i--)
        {
            BB_GameEvents.DieScoreResult entry = result.diceResults[i];
            if (entry != null && entry.isPlayer == isPlayer && entry.die)
                return entry.die;
        }
        return null;
    }

    static string FormatSigned(int value) => value >= 0 ? $"+{value}" : value.ToString();

    void ClearScorePopups()
    {
        if (scorePresentationRoutine != null)
        {
            StopCoroutine(scorePresentationRoutine);
            scorePresentationRoutine = null;
        }
        for (int i = scorePopups.Count - 1; i >= 0; i--)
        {
            if (scorePopups[i])
                Destroy(scorePopups[i]);
        }
        scorePopups.Clear();
    }

    void UpdateScoreText()
    {
        if (scoreText == null || gameState == null)
            return;

        scoreText.text = $"Score {gameState.playerRoundWins.Value} - {gameState.opponentRoundWins.Value}";
    }

    void UpdateCurrencyText()
    {
        if (currencyText == null || gameState == null)
            return;

        currencyText.text = $"Cigarettes amount: {gameState.currentCurrency.Value}";
    }

    void EnsureStatusTexts()
    {
        if (!phaseText)
            phaseText = FindOrCreateText("phaseText", new Vector2(0f, -210f), new Vector2(900f, 50f));
        if (!scoreText)
            scoreText = FindOrCreateText("scoreText", new Vector2(0f, -240f), new Vector2(600f, 50f));
        if (!rollResultText)
            rollResultText = FindOrCreateText("rollResultText", new Vector2(0f, -286f), new Vector2(900f, 120f));
        if (!currencyText)
            currencyText = FindOrCreateText("currencyText", new Vector2(420f, 310f), new Vector2(320f, 50f));
        if (!ownedItemsText)
            ownedItemsText = FindOrCreateScreenText("ownedItemsText", new Vector2(-40f, -140f), new Vector2(420f, 230f));
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        if (!debugHotkeysText)
            debugHotkeysText = FindOrCreateDebugHotkeysText();
#endif

        if (phaseText)
            phaseText.text = string.Empty;
        if (scoreText)
            scoreText.text = string.Empty;
        if (rollResultText)
            rollResultText.text = string.Empty;
        if (currencyText)
        {
            currencyText.alignment = TextAlignmentOptions.Right;
            currencyText.text = string.Empty;
        }
        if (ownedItemsText)
        {
            ownedItemsText.alignment = TextAlignmentOptions.TopLeft;
            ownedItemsText.fontSize = 22f;
            ownedItemsText.text = "Owned items\nNone";
        }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        if (debugHotkeysText)
        {
            debugHotkeysText.raycastTarget = false;
            debugHotkeysText.text = DebugHotkeys;
        }
#endif
    }

    void TryBindGameEvents()
    {
        if (gameEventsSubscribed)
            return;

        if (!gameEvents && BlackboardManager.Instance != null)
            gameEvents = BlackboardManager.Instance.GetBlackboard(DiceBlackboards.GameEvents) as BB_GameEvents;

        if (!gameEvents)
            return;

        gameEvents.roundScoreReady.AddListener(OnRoundScoreReady);
        gameEvents.roundScorePresentationComplete.AddListener(ClearScorePopups);
        gameEvents.roundStart.AddListener(OnRoundStart);
        gameEventsSubscribed = true;
    }

    void TryBindShopState()
    {
        if (shopStateSubscribed)
            return;

        if (!shopState && BlackboardManager.Instance != null)
            shopState = BlackboardManager.Instance.GetBlackboard(DiceBlackboards.ShopState) as BB_ShopState;

        if (!shopState)
            return;

        shopState.inventorySlots.AddListenerAndUpdate(OnInventoryChanged);
        shopState.activeConsumables.AddListener(OnActiveConsumablesChanged);
        shopState.consumableNavigationActive.AddListener(OnConsumableNavigationChanged);
        shopState.consumableNavigationIndex.AddListener(OnConsumableNavigationIndexChanged);
        shopStateSubscribed = true;
    }

    void OnDestroy()
    {
        ClearScorePopups();
        if (gameEventsSubscribed && gameEvents)
        {
            gameEvents.roundScoreReady.RemoveListener(OnRoundScoreReady);
            gameEvents.roundScorePresentationComplete.RemoveListener(ClearScorePopups);
            gameEvents.roundStart.RemoveListener(OnRoundStart);
        }
        if (gameState)
            gameState.opponentSelectedDice.RemoveListener(OnOpponentSelectionChanged);
        if (shopStateSubscribed && shopState)
        {
            shopState.inventorySlots.RemoveListener(OnInventoryChanged);
            shopState.activeConsumables.RemoveListener(OnActiveConsumablesChanged);
            shopState.consumableNavigationActive.RemoveListener(OnConsumableNavigationChanged);
            shopState.consumableNavigationIndex.RemoveListener(OnConsumableNavigationIndexChanged);
        }
    }

    void OnInventoryChanged(List<BB_ShopState.ShopItemSlot> inventory)
    {
        currentInventory = inventory;
        UpdateOwnedItemsText();
    }

    void OnOpponentSelectionChanged(List<BaseDie> dice)
    {
        UpdateOwnedItemsText();
    }

    void OnActiveConsumablesChanged(List<BB_ShopState.ShopItemSlot> consumables)
    {
        UpdateOwnedItemsText();
    }

    void OnConsumableNavigationChanged(bool active)
    {
        UpdateOwnedItemsText();
    }

    void OnConsumableNavigationIndexChanged(int index)
    {
        UpdateOwnedItemsText();
    }

    void UpdateOwnedItemsText()
    {
        if (!ownedItemsText)
            return;

        var itemOrder = new List<string>();
        var itemCounts = new Dictionary<string, int>();

        if (currentInventory != null)
        {
            for (int i = 0; i < currentInventory.Count; i++)
            {
                var slot = currentInventory[i];
                if (slot == null)
                    continue;

                string itemName = GetItemDisplayName(slot);
                if (!itemCounts.ContainsKey(itemName))
                {
                    itemOrder.Add(itemName);
                    itemCounts[itemName] = 0;
                }
                itemCounts[itemName]++;
            }
        }

        var text = new StringBuilder("Owned items");
        if (itemOrder.Count == 0)
        {
            text.Append("\nNone");
        }
        else
        {
            for (int i = 0; i < itemOrder.Count; i++)
            {
                string itemName = itemOrder[i];
                text.Append("\n- ").Append(itemName);
                if (itemCounts[itemName] > 1)
                    text.Append(" x").Append(itemCounts[itemName]);
            }
        }

        bool hasConsumable = false;
        if (currentInventory != null)
        {
            for (int i = 0; i < currentInventory.Count; i++)
            {
                var slot = currentInventory[i];
                if (slot != null && slot.definition &&
                    slot.definition.Category == GameplayItemCategory.Consumable)
                {
                    hasConsumable = true;
                    break;
                }
            }
        }

        bool navigatingConsumables = shopState != null && shopState.consumableNavigationActive.Value;
        if (navigatingConsumables)
        {
            int index = shopState.consumableNavigationIndex.Value;
            BB_ShopState.ShopItemSlot focused = currentInventory != null && index >= 0 && index < currentInventory.Count
                ? currentInventory[index]
                : null;
            text.Append("\n\nConsumable focus");
            text.Append("\n").Append(focused != null ? GetItemDisplayName(focused) : "None");
            text.Append("\nA/D browse | Space use | W dice");
        }
        else if (hasConsumable && gameState != null && gameState.matchState.Value == MatchState.RoundDeclaration)
        {
            text.Append("\n\nS: consumables");
        }

        List<BB_ShopState.ShopItemSlot> activeConsumables = shopState != null
            ? shopState.activeConsumables.Value
            : null;
        if (ConsumableRules.HasEffect(activeConsumables, GameplayItemEffect.Earbud))
        {
            int plannedDice = gameState != null && gameState.opponentSelectedDice.Value != null
                ? gameState.opponentSelectedDice.Value.Count
                : 0;
            text.Append("\nEarbud: opponent plans ").Append(plannedDice).Append(" dice");
        }

        List<TableRuleId> ownedRules = gameState != null ? gameState.ownedTableRules.Value : null;
        text.Append("\n\nTable rules");
        if (ownedRules == null || ownedRules.Count == 0)
        {
            text.Append("\nNone");
        }
        else
        {
            for (int i = 0; i < ownedRules.Count; i++)
            {
                TableRuleDefinition definition = GetTableRuleDefinition(ownedRules[i]);
                text.Append("\n- ").Append(definition != null ? definition.DisplayName : ownedRules[i].ToString());
            }
        }

        ownedItemsText.text = text.ToString();
    }

    TableRuleDefinition GetTableRuleDefinition(TableRuleId id)
    {
        return TableRuleRules.GetDefinition(
            gameRules != null ? gameRules.tableRules.Value : null,
            id);
    }

    static string GetItemDisplayName(BB_ShopState.ShopItemSlot slot)
    {
        if (slot.definition)
            return slot.definition.DisplayName;
        if (!string.IsNullOrWhiteSpace(slot.itemId))
            return WithoutCloneSuffix(slot.itemId);
        return "Unknown item";
    }

    static string WithoutCloneSuffix(string objectName)
    {
        const string cloneSuffix = "(Clone)";
        if (string.IsNullOrEmpty(objectName) || !objectName.EndsWith(cloneSuffix))
            return objectName;

        return objectName.Substring(0, objectName.Length - cloneSuffix.Length).TrimEnd();
    }

    static string GetDieDisplayText(BaseDie die)
    {
        string label = WithoutCloneSuffix(die.name);
        DieUpgradeState upgrade = die.GetComponent<DieUpgradeState>();
        if (!upgrade || upgrade.Type != DieUpgradeType.Brushed || upgrade.AffectedSides.Count == 0)
            return label;

        return $"{label}\nErased face: {upgrade.AffectedSides[0]}";
    }

    TMP_Text FindOrCreateScreenText(string objectName, Vector2 anchoredPosition, Vector2 size)
    {
        Transform uiParent = transform.parent ? transform.parent : transform;
        var existing = uiParent.Find(objectName);
        if (existing)
        {
            var existingTmp = existing.GetComponent<TMP_Text>();
            if (existingTmp)
                return existingTmp;
        }

        var go = new GameObject(objectName, typeof(RectTransform), typeof(TextMeshProUGUI));
        var rect = go.GetComponent<RectTransform>();
        rect.SetParent(uiParent, false);
        rect.anchorMin = new Vector2(1f, 1f);
        rect.anchorMax = new Vector2(1f, 1f);
        rect.pivot = new Vector2(1f, 1f);
        rect.anchoredPosition = anchoredPosition;
        rect.sizeDelta = size;

        var tmp = go.GetComponent<TextMeshProUGUI>();
        tmp.alignment = TextAlignmentOptions.TopRight;
        tmp.fontSize = currentDieText ? currentDieText.fontSize : 24f;
        tmp.color = currentDieText ? currentDieText.color : Color.white;
        if (currentDieText != null)
            tmp.font = currentDieText.font;

        return tmp;
    }

    TMP_Text FindOrCreateText(string objectName, Vector2 anchoredPosition, Vector2 size)
    {
        var existing = transform.Find(objectName);
        if (existing)
        {
            var existingTmp = existing.GetComponent<TMP_Text>();
            if (existingTmp)
                return existingTmp;
        }

        var go = new GameObject(objectName, typeof(RectTransform), typeof(TextMeshProUGUI));
        var rect = go.GetComponent<RectTransform>();
        rect.SetParent(transform, false);
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = anchoredPosition;
        rect.sizeDelta = size;
        rect.pivot = new Vector2(0.5f, 0.5f);

        var tmp = go.GetComponent<TextMeshProUGUI>();
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.fontSize = currentDieText ? currentDieText.fontSize : 24f;
        tmp.color = currentDieText ? currentDieText.color : Color.white;
        if (currentDieText != null)
            tmp.font = currentDieText.font;

        return tmp;
    }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
    TMP_Text FindOrCreateDebugHotkeysText()
    {
        const string objectName = "debugHotkeysText";
        Transform uiParent = transform.parent ? transform.parent : transform;
        var existing = uiParent.Find(objectName);
        if (existing)
        {
            var existingTmp = existing.GetComponent<TMP_Text>();
            if (existingTmp)
                return existingTmp;
        }

        var go = new GameObject(objectName, typeof(RectTransform), typeof(TextMeshProUGUI));
        var rect = go.GetComponent<RectTransform>();
        rect.SetParent(uiParent, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.zero;
        rect.pivot = Vector2.zero;
        rect.anchoredPosition = new Vector2(24f, 20f);
        rect.sizeDelta = new Vector2(1120f, 72f);

        var tmp = go.GetComponent<TextMeshProUGUI>();
        tmp.alignment = TextAlignmentOptions.BottomLeft;
        tmp.fontSize = 18f;
        tmp.raycastTarget = false;
        tmp.color = currentDieText
            ? new Color(currentDieText.color.r, currentDieText.color.g, currentDieText.color.b, 0.75f)
            : new Color(1f, 1f, 1f, 0.75f);
        if (currentDieText != null)
            tmp.font = currentDieText.font;

        return tmp;
    }
#endif
}
