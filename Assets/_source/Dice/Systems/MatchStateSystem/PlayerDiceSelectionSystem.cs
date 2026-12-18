using System.Collections.Generic;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Dice selection: toggles existing table dice on/off, then fires a roll with the selected dice.
/// </summary>
public class PlayerDiceSelectionSystem : SystemBase<BB_Dummy>
{
    [SerializeField] DiceBenchSystem bench; // provides runtime dice instances
    [SerializeField] Renderer[] selectionHighlights; // optional outline/highlight renderers matching tableDice indices
    [SerializeField] string outlineChildName = "Outline";
    [SerializeField] bool mirrorSelectionToOpponent = true;

    BB_GameState gameState;
    BB_GameEvents gameEvents;
    BB_CameraState cameraState;
    BB_GameRules gameRules;
    BB_ShopState shopState;

    int cursorIndex;
    bool[] selected;
    bool wasSelectionEnabled;

    public int CursorIndex => cursorIndex;
    public int SelectedCount
    {
        get
        {
            int count = 0;
            for (int i = 0; i < selected.Length; i++)
            {
                if (selected[i])
                    count++;
            }
            return count;
        }
    }

    public BaseDie CurrentDie
    {
        get
        {
            var diceList = bench != null ? bench.RuntimeDice : null;
            if (diceList == null || cursorIndex < 0 || cursorIndex >= diceList.Count)
                return null;
            return diceList[cursorIndex];
        }
    }

    public bool IsChoosingDieUpgradeTarget => IsDieUpgradeSelectionActive();
    public string CurrentDieUpgradeName
    {
        get
        {
            var upgrade = CurrentDie ? CurrentDie.GetComponent<DieUpgradeState>() : null;
            return upgrade && upgrade.IsUpgraded ? upgrade.DisplayName : string.Empty;
        }
    }

    protected override void Awake()
    {
        base.Awake();
        gameState = GetBlackboard(DiceBlackboards.GameState) as BB_GameState;
        gameEvents = GetBlackboard(DiceBlackboards.GameEvents) as BB_GameEvents;
        cameraState = GetBlackboard(DiceBlackboards.CameraState) as BB_CameraState;
        gameRules = GetBlackboard(DiceBlackboards.GameRules) as BB_GameRules;
        shopState = GetBlackboard(DiceBlackboards.ShopState) as BB_ShopState;

        int count = bench && bench.RuntimeDice != null ? bench.RuntimeDice.Count : 0;
        selected = new bool[count];

        if (gameState != null)
        {
            gameState.matchState.AddListener(OnMatchStateChanged);
        }
        if (shopState != null)
        {
            shopState.consumableUsed.AddListener(OnConsumableUsed);
            shopState.activeConsumables.AddListener(OnActiveConsumablesChanged);
        }
    }

    void OnMatchStateChanged(MatchState state)
    {
        if (state == MatchState.RoundDeclaration)
        {
            ResetSelection();
        }
    }

    protected override void Update()
    {
        base.Update();
        if (gameState == null || gameEvents == null)
            return;

        if (gameState.matchState.Value == MatchState.RoundDeclaration &&
            Pressed(KeyCode.V, Key.V))
        {
            ToggleDeclarationCamera();
        }

        bool selectionEnabled = IsSelectionEnabled();
        if (!selectionEnabled)
        {
            if (wasSelectionEnabled)
            {
                SetHighlightsEnabled(false);
                wasSelectionEnabled = false;
            }
            return;
        }

        if (!wasSelectionEnabled)
        {
            EnsureHighlightsFromDice();
            UpdateHighlights();
            wasSelectionEnabled = true;
            // Do not consume the Space press that opened die-upgrade targeting.
            return;
        }

        int count = bench && bench.RuntimeDice != null ? bench.RuntimeDice.Count : 0;
        cursorIndex = Mathf.Clamp(cursorIndex, 0, Mathf.Max(0, count - 1));
        bool choosingUpgradeTarget = IsDieUpgradeSelectionActive();
        bool cursorMoved = false;
        if (Pressed(KeyCode.A, Key.A) || Pressed(KeyCode.LeftArrow, Key.LeftArrow))
        {
            cursorIndex = Mathf.Clamp(cursorIndex - 1, 0, Mathf.Max(0, count - 1));
            cursorMoved = true;
        }
        if (Pressed(KeyCode.D, Key.D) || Pressed(KeyCode.RightArrow, Key.RightArrow))
        {
            cursorIndex = Mathf.Clamp(cursorIndex + 1, 0, Mathf.Max(0, count - 1));
            cursorMoved = true;
        }
        if (cursorMoved)
            UpdateHighlights();

        if (Pressed(KeyCode.Space, Key.Space))
        {
            if (choosingUpgradeTarget)
            {
                RequestCurrentDieUpgradeTarget();
            }
            else if (count > 0 && cursorIndex < selected.Length)
            {
                selected[cursorIndex] = !selected[cursorIndex];
                UpdateHighlights();
                UpdateEarbudPreview();
            }
        }

        if (choosingUpgradeTarget && Pressed(KeyCode.Escape, Key.Escape))
        {
            using (shopState.Scope(this))
                shopState.dieUpgradeCancelRequest.Invoke(this);
        }
        else if (!choosingUpgradeTarget &&
                 (Pressed(KeyCode.Return, Key.Enter) || Pressed(KeyCode.E, Key.E)))
        {
            CommitSelectionAndRoll();
        }
    }

    void ToggleDeclarationCamera()
    {
        if (cameraState == null)
            return;

        CameraState current = cameraState.cameraState.Value;
        CameraState next;
        if (current == CameraState.LockedOnTable)
            next = CameraState.LockedOnDiceRoll;
        else if (current == CameraState.LockedOnDiceRoll)
            next = CameraState.LockedOnTable;
        else
            return;

        using (cameraState.Scope(this))
            cameraState.cameraState.Value = next;
    }

    bool IsSelectionEnabled()
    {
        if (IsDieUpgradeSelectionActive())
            return true;

        if (gameState.matchState.Value != MatchState.RoundDeclaration)
            return false;

        if (shopState != null && shopState.consumableNavigationActive.Value)
            return false;

        if (cameraState == null)
            return true;

        return cameraState.cameraState.Value == CameraState.LockedOnDiceRoll;
    }

    bool IsDieUpgradeSelectionActive()
    {
        return gameState != null && gameState.matchState.Value == MatchState.Shopping &&
               shopState != null && shopState.pendingDieUpgradeShopIndex.Value >= 0;
    }

    void RequestCurrentDieUpgradeTarget()
    {
        if (!IsDieUpgradeSelectionActive() || CurrentDie == null)
            return;

        using (shopState.Scope(this))
            shopState.dieUpgradeTargetRequest.Invoke(CurrentDie, this);
    }

    public void LaunchSelectedDiceFromUI()
    {
        if (!IsSelectionEnabled())
            return;

        CommitSelectionAndRoll();
    }

    void CommitSelectionAndRoll()
    {
        List<BaseDie> playerDice = new List<BaseDie>();
        var diceList = bench != null ? bench.RuntimeDice : null;
        for (int i = 0; diceList != null && i < diceList.Count; i++)
        {
            if (diceList[i] && i < selected.Length && selected[i])
                playerDice.Add(diceList[i]);
        }
        GetAllowedDeclarationRange(out int minimum, out int maximum);
        if (playerDice.Count < minimum || playerDice.Count > maximum)
            return; // selection violates the current table-rule range

        // Stop showing selection visuals as soon as roll starts.
        SetHighlightsEnabled(false);
        wasSelectionEnabled = false;

        List<BaseDie> opponentDice = new List<BaseDie>();
        if (mirrorSelectionToOpponent)
        {
            bool earbudActive = ConsumableRules.HasEffect(
                shopState != null ? shopState.activeConsumables.Value : null,
                GameplayItemEffect.Earbud);
            List<BaseDie> preview = gameState.opponentSelectedDice.Value;
            opponentDice = earbudActive && preview != null && preview.Count > 0
                ? new List<BaseDie>(preview)
                : BuildOpponentDiceSelection(playerDice);
        }

        using (gameState.Scope(this))
        {
            gameState.playerSelectedDice.Value = playerDice;
            gameState.opponentSelectedDice.Value = opponentDice;
            gameState.previousDeclarationCount.Value = playerDice.Count;
            gameState.playerFinishedDeclaring.Invoke(this);
        }

        using (gameEvents.Scope(this))
        {
            gameEvents.rollDiceRequest.Invoke(new BB_GameEvents.RollDiceRequest()
            {
                playerDice = new List<BaseDie>(playerDice),
                opponentDice = new List<BaseDie>(opponentDice),
                useDesiredOutcome = false
            }, this);
        }
    }

    void UpdateHighlights()
    {
        if (selectionHighlights == null)
            return;
        for (int i = 0; i < selectionHighlights.Length; i++)
        {
            if (!selectionHighlights[i])
                continue;
            bool isSelected = !IsDieUpgradeSelectionActive() && i < selected.Length && selected[i];
            bool isCursor = i == cursorIndex;
            selectionHighlights[i].enabled = isSelected || isCursor;
        }
    }

    void SetHighlightsEnabled(bool enabled)
    {
        if (selectionHighlights == null)
            return;

        for (int i = 0; i < selectionHighlights.Length; i++)
        {
            if (!selectionHighlights[i])
                continue;
            selectionHighlights[i].enabled = enabled;
        }
    }

    void ResetSelection()
    {
        var diceList = bench != null ? bench.RuntimeDice : null;
        int count = diceList != null ? diceList.Count : 0;
        if (selected == null || selected.Length != count)
            selected = new bool[count];
        else
        {
            for (int i = 0; i < selected.Length; i++)
                selected[i] = false;
        }
        cursorIndex = 0;
        wasSelectionEnabled = false;
        EnsureHighlightsFromDice();
        if (IsSelectionEnabled())
        {
            UpdateHighlights();
            wasSelectionEnabled = true;
        }
        else
        {
            SetHighlightsEnabled(false);
        }

        UpdateEarbudPreview();
    }

    void OnConsumableUsed(BB_ShopState.ShopItemSlot _)
    {
        // The GDD treats dice and consumable commitment as mutually exclusive.
        // Using one consumable clears the current declaration without consuming the round.
        ResetSelection();
    }

    void OnActiveConsumablesChanged(List<BB_ShopState.ShopItemSlot> _)
    {
        UpdateEarbudPreview();
    }

    void EnsureHighlightsFromDice()
    {
        var diceList = bench != null ? bench.RuntimeDice : null;
        int count = diceList != null ? diceList.Count : 0;
        if (count == 0)
        {
            selectionHighlights = new Renderer[0];
            return;
        }

        if (selectionHighlights == null || selectionHighlights.Length != count)
            selectionHighlights = new Renderer[count];

        for (int i = 0; i < count; i++)
        {
            if (selectionHighlights[i])
                continue;
            var die = diceList[i];
            if (!die)
                continue;
            var outline = die.transform.Find(outlineChildName);
            if (outline)
            {
                int overlayLayer = LayerMask.NameToLayer("dice-outline");
                outline.gameObject.layer = overlayLayer >= 0 ? overlayLayer : die.gameObject.layer;
            }
            selectionHighlights[i] = outline ? outline.GetComponent<Renderer>() : null;
        }
    }

    bool Pressed(KeyCode legacyKey, Key newKey)
    {
#if ENABLE_INPUT_SYSTEM
        var kb = Keyboard.current;
        if (kb != null)
        {
            var ctrl = kb[newKey];
            if (ctrl != null && ctrl.wasPressedThisFrame)
                return true;
        }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(legacyKey))
            return true;
#endif
        return false;
    }

    List<BaseDie> BuildOpponentDiceSelection(List<BaseDie> playerDice)
    {
        List<BaseDie> result = new List<BaseDie>();
        var allDice = bench != null ? bench.OpponentRuntimeDice : null;
        int availableCount = allDice != null ? allDice.Count : 0;
        if (availableCount == 0)
            return result;

        int target = playerDice != null ? playerDice.Count : 0;
        int minCount = 1;
        int maxCount = availableCount;

        if (gameState != null)
        {
            if (gameState.opponentBaseDiceCount.Value > 0)
                target = gameState.opponentBaseDiceCount.Value;

            target += gameState.opponentSkillDiceBonus.Value;
            target += gameState.opponentDiceCountOffset.Value;
            minCount = Mathf.Max(1, gameState.opponentMinDiceCount.Value);

            int configuredMax = gameState.opponentMaxDiceCount.Value;
            if (configuredMax > 0)
                maxCount = Mathf.Min(maxCount, configuredMax);
        }

        target += ConsumableRules.GetOpponentDiceCountAdjustment(
            shopState != null ? shopState.activeConsumables.Value : null);

        GetAllowedDeclarationRange(availableCount, out int ruleMinimum, out int ruleMaximum);
        minCount = Mathf.Max(minCount, ruleMinimum);
        maxCount = Mathf.Min(maxCount, ruleMaximum);
        if (maxCount < minCount)
            maxCount = minCount;

        target = Mathf.Clamp(target, minCount, maxCount);
        if (target <= 0)
            return result;

        var availableIndices = new List<int>(availableCount);
        for (int i = 0; i < availableCount; i++)
        {
            if (allDice[i])
                availableIndices.Add(i);
        }
        for (int i = availableIndices.Count - 1; i > 0; i--)
        {
            int swapIndex = Random.Range(0, i + 1);
            (availableIndices[i], availableIndices[swapIndex]) =
                (availableIndices[swapIndex], availableIndices[i]);
        }

        int selectedCount = Mathf.Min(target, availableIndices.Count);
        for (int i = 0; i < selectedCount; i++)
            result.Add(allDice[availableIndices[i]]);

        return result;
    }

    void UpdateEarbudPreview()
    {
        if (gameState == null || shopState == null ||
            gameState.matchState.Value != MatchState.RoundDeclaration)
            return;

        bool revealed = ConsumableRules.HasEffect(
            shopState.activeConsumables.Value,
            GameplayItemEffect.Earbud);
        using (gameState.Scope(this))
        {
            gameState.opponentSelectedDice.Value = revealed
                ? BuildOpponentDiceSelection(GetCurrentlySelectedDice())
                : new List<BaseDie>();
        }
    }

    List<BaseDie> GetCurrentlySelectedDice()
    {
        var result = new List<BaseDie>();
        var diceList = bench != null ? bench.RuntimeDice : null;
        for (int i = 0; diceList != null && i < diceList.Count; i++)
        {
            if (diceList[i] && i < selected.Length && selected[i])
                result.Add(diceList[i]);
        }
        return result;
    }

    public void GetAllowedDeclarationRange(out int minimum, out int maximum)
    {
        int available = bench != null && bench.RuntimeDice != null
            ? bench.RuntimeDice.Count
            : 0;
        GetAllowedDeclarationRange(available, out minimum, out maximum);
    }

    void GetAllowedDeclarationRange(int available, out int minimum, out int maximum)
    {
        TableRuleRules.GetDeclarationRange(
            gameState != null ? gameState.previousDeclarationCount.Value : 0,
            available,
            gameRules != null ? gameRules.tableRules.Value : null,
            gameState != null ? gameState.ownedTableRules.Value : null,
            out minimum,
            out maximum);
    }

    void OnDestroy()
    {
        if (gameState != null)
            gameState.matchState.RemoveListener(OnMatchStateChanged);
        if (shopState != null)
        {
            shopState.consumableUsed.RemoveListener(OnConsumableUsed);
            shopState.activeConsumables.RemoveListener(OnActiveConsumablesChanged);
        }
    }

}
