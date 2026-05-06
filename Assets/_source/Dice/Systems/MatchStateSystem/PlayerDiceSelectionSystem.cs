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

    protected override void Awake()
    {
        base.Awake();
        gameState = GetBlackboard(DiceBlackboards.GameState) as BB_GameState;
        gameEvents = GetBlackboard(DiceBlackboards.GameEvents) as BB_GameEvents;
        cameraState = GetBlackboard(DiceBlackboards.CameraState) as BB_CameraState;

        int count = bench && bench.RuntimeDice != null ? bench.RuntimeDice.Count : 0;
        selected = new bool[count];

        if (gameState != null)
        {
            gameState.matchState.AddListener(OnMatchStateChanged);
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
        }

        int count = bench && bench.RuntimeDice != null ? bench.RuntimeDice.Count : 0;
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

        if (Pressed(KeyCode.Space, Key.Space) || Pressed(KeyCode.Return, Key.Enter))
        {
            if (count > 0 && cursorIndex < selected.Length)
            {
                selected[cursorIndex] = !selected[cursorIndex];
                UpdateHighlights();
            }
        }

        if (Pressed(KeyCode.E, Key.E))
        {
            CommitSelectionAndRoll();
        }
    }

    bool IsSelectionEnabled()
    {
        if (gameState.matchState.Value != MatchState.RoundDeclaration)
            return false;

        if (cameraState == null)
            return true;

        return cameraState.cameraState.Value == CameraState.LockedOnDiceRoll;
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
        if (playerDice.Count == 0)
            return; // nothing selected

        // Stop showing selection visuals as soon as roll starts.
        SetHighlightsEnabled(false);
        wasSelectionEnabled = false;

        List<BaseDie> opponentDice = new List<BaseDie>();
        if (mirrorSelectionToOpponent)
            opponentDice = BuildOpponentDiceSelection(playerDice);

        using (gameState.Scope(this))
        {
            gameState.playerSelectedDice.Value = playerDice;
            gameState.opponentSelectedDice.Value = opponentDice;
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
            bool isSelected = i < selected.Length && selected[i];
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
        var allDice = bench != null ? bench.RuntimeDice : null;
        int availableCount = allDice != null ? allDice.Count : 0;
        if (availableCount == 0)
            return result;

        int target = playerDice != null ? playerDice.Count : 0;
        int minCount = 0;
        int maxCount = availableCount;

        if (gameState != null)
        {
            if (gameState.opponentBaseDiceCount.Value > 0)
                target = gameState.opponentBaseDiceCount.Value;

            target += gameState.opponentSkillDiceBonus.Value;
            target += gameState.opponentDiceCountOffset.Value;
            minCount = Mathf.Max(0, gameState.opponentMinDiceCount.Value);

            int configuredMax = gameState.opponentMaxDiceCount.Value;
            if (configuredMax > 0)
                maxCount = Mathf.Min(maxCount, configuredMax);
        }

        target = Mathf.Clamp(target, minCount, maxCount);
        if (target <= 0)
            return result;

        List<BaseDie> selectedPool = new List<BaseDie>();
        if (playerDice != null)
        {
            for (int i = 0; i < playerDice.Count; i++)
            {
                if (playerDice[i])
                    selectedPool.Add(playerDice[i]);
            }
        }

        if (selectedPool.Count > 0)
        {
            int useFromSelection = Mathf.Min(target, selectedPool.Count);
            for (int i = 0; i < useFromSelection; i++)
                result.Add(selectedPool[i]);
        }

        if (result.Count < target)
        {
            for (int i = 0; i < availableCount && result.Count < target; i++)
            {
                var die = allDice[i];
                if (!die || result.Contains(die))
                    continue;
                result.Add(die);
            }
        }

        if (result.Count < target && selectedPool.Count > 0)
        {
            while (result.Count < target)
            {
                var die = selectedPool[Random.Range(0, selectedPool.Count)];
                if (die)
                    result.Add(die);
                else
                    break;
            }
        }

        if (result.Count < target)
        {
            while (result.Count < target)
            {
                var die = allDice[Random.Range(0, availableCount)];
                if (die)
                    result.Add(die);
                else
                    break;
            }
        }

        return result;
    }

}
