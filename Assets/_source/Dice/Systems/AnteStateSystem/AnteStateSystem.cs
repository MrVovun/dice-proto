using System;
using System.Collections.Generic;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

public class AnteStateSystem : SystemBase<BB_Dummy>
{
    BB_GameState gameState;
    BB_GameRules gameRules;
    BB_GameEvents gameEvents;
    BB_GameAssets gameAssets;

    [SerializeField] float opponentDefeatFallbackDelay = 8f;
    bool waitingForOpponentDefeat;
    System.Random offerRandom;

    protected override void Awake()
    {
        base.Awake();
        gameState = GetBlackboard(DiceBlackboards.GameState) as BB_GameState;
        gameRules = GetBlackboard(DiceBlackboards.GameRules) as BB_GameRules;
        gameEvents = GetBlackboard(DiceBlackboards.GameEvents) as BB_GameEvents;
        gameAssets = GetBlackboard(DiceBlackboards.GameAssets) as BB_GameAssets;
        offerRandom = new System.Random();

        gameState.runState.AddListener(OnRunStateChanged);
        gameState.matchState.AddListener(OnMatchStateChanged);
        if (gameEvents != null)
        {
            gameEvents.opponentDefeatComplete.AddListener(OnOpponentDefeatComplete);
            gameEvents.tableRuleSelectionRequest.AddListener(OnTableRuleSelectionRequest);
        }
    }

    private void OnRunStateChanged(RunState state)
    {
        switch (state) 
        {
            case RunState.WaitingToStartRun:  
                break;
            case RunState.NewRunStarted:
                using (gameState.Scope(this))
                {
                    gameState.currentAnte.Value = 1;
                    gameState.currentMatch.Value = 1;
                    gameState.previousDeclarationCount.Value = 0;
                    gameState.tableRuleSelectionRequired.Value = false;
                    gameState.offeredTableRules.Value = new List<TableRuleId>();
                    gameState.ownedTableRules.Value = new List<TableRuleId>();
                    gameState.nextOpponentOverride.Value = OpponentId.None;
                    gameState.anteState.Value = AnteState.NewAnteStarted;
                    gameState.anteState.Value = AnteState.Preparation;
                    gameState.anteState.Value = AnteState.StartingNewMatch; 
                }
                break;
            case RunState.RunInProgress:
                break;
            case RunState.RunEnded:
                break;
            default:
                break;
        }
    }

    private void OnMatchStateChanged(MatchState state)
    {
        switch (state)
        {
            case MatchState.MatchEnded:
                // process match results and make decisions
                using(gameState.Scope(this))
                {
                    if(gameState.lastMatchResult.Value == Result.Win)
                    {
                        // AnimationSystem owns the execution beat. Do not select
                        // the next opponent until the current body has finished
                        // its death animation and disappeared.
                        waitingForOpponentDefeat = true;
                        CancelInvoke(nameof(BeginTableRuleSelection));
                        Invoke(nameof(BeginTableRuleSelection), Mathf.Max(0.1f, opponentDefeatFallbackDelay));
                    }
                    else
                    {
                        gameState.lastAnteResult.Value = Result.Loss;
                        gameState.anteState.Value = AnteState.AnteEnded;
                    }
                }
                break;
            default:
                break;
        }
    }

    void OnOpponentDefeatComplete()
    {
        if (!waitingForOpponentDefeat)
            return;

        BeginTableRuleSelection();
    }

    void BeginTableRuleSelection()
    {
        CancelInvoke(nameof(BeginTableRuleSelection));
        if (!waitingForOpponentDefeat || gameState == null)
            return;
        if (gameState.matchState.Value != MatchState.MatchEnded ||
            gameState.lastMatchResult.Value != Result.Win)
            return;

        List<TableRuleDefinition> definitions = GetTableRuleDefinitions();
        List<TableRuleId> owned = gameState.ownedTableRules.Value ?? new List<TableRuleId>();
        int offerCount = gameRules != null && gameRules.tableRuleOfferCount.Value > 0
            ? gameRules.tableRuleOfferCount.Value
            : 3;

        List<TableRuleId> offer = TableRuleRules.BuildOffer(
            definitions,
            owned,
            offerCount,
            offerRandom,
            IsRuleAvailable);

        bool hasSelectableRule = false;
        for (int i = 0; i < offer.Count; i++)
        {
            if (!TableRuleRules.IsOwned(owned, offer[i]))
            {
                hasSelectableRule = true;
                break;
            }
        }

        // Once the catalog is exhausted there is no legal required choice.
        if (!hasSelectableRule)
        {
            CompleteWinningMatch();
            return;
        }

        using (gameState.Scope(this))
        {
            gameState.offeredTableRules.Value = offer;
            gameState.tableRuleSelectionRequired.Value = true;
            gameState.matchState.Value = MatchState.TableRuleSelection;
        }
    }

    void OnTableRuleSelectionRequest(TableRuleId selectedId)
    {
        if (!waitingForOpponentDefeat || gameState == null ||
            gameState.matchState.Value != MatchState.TableRuleSelection)
            return;

        List<TableRuleId> offer = gameState.offeredTableRules.Value;
        List<TableRuleId> owned = gameState.ownedTableRules.Value ?? new List<TableRuleId>();
        TableRuleDefinition definition = TableRuleRules.GetDefinition(GetTableRuleDefinitions(), selectedId);

        if (offer == null || !offer.Contains(selectedId) || definition == null ||
            !definition.enabled || !IsRuleAvailable(definition))
        {
            RejectSelection("That table rule is not available in this offer.");
            return;
        }

        if (TableRuleRules.IsOwned(owned, selectedId))
        {
            RejectSelection($"{definition.DisplayName} is already active.");
            return;
        }

        var updatedOwned = new List<TableRuleId>(owned) { selectedId };
        using (gameState.Scope(this))
        {
            gameState.ownedTableRules.Value = updatedOwned;
            gameState.tableRuleSelectionRequired.Value = false;
            gameState.offeredTableRules.Value = new List<TableRuleId>();

            if (definition.effect == TableRuleEffect.NextOpponent)
            {
                int matchesPerAnte = GetMatchesPerAnte();
                if (gameState.currentMatch.Value < matchesPerAnte)
                {
                    // This is a true ladder skip: the next match becomes the final match.
                    gameState.currentMatch.Value = Mathf.Max(
                        gameState.currentMatch.Value,
                        matchesPerAnte - 1);
                    gameState.nextOpponentOverride.Value = definition.opponent != OpponentId.None
                        ? definition.opponent
                        : OpponentId.Jester;
                }
            }
        }

        if (gameEvents != null)
        {
            using (gameEvents.Scope(this))
                gameEvents.tableRuleSelected.Invoke(selectedId, this);
        }

        CompleteWinningMatch();
    }

    void RejectSelection(string reason)
    {
        if (gameEvents == null)
            return;

        using (gameEvents.Scope(this))
            gameEvents.tableRuleSelectionRejected.Invoke(reason, this);
    }

    void CompleteWinningMatch()
    {
        CancelInvoke(nameof(BeginTableRuleSelection));
        if (!waitingForOpponentDefeat || gameState == null)
            return;

        MatchState state = gameState.matchState.Value;
        if ((state != MatchState.MatchEnded && state != MatchState.TableRuleSelection) ||
            gameState.lastMatchResult.Value != Result.Win)
            return;

        waitingForOpponentDefeat = false;
        if (gameEvents != null)
        {
            using (gameEvents.Scope(this))
                gameEvents.opponentDefeatProgression.Invoke(this);
        }

        using (gameState.Scope(this))
        {
            gameState.tableRuleSelectionRequired.Value = false;
            gameState.offeredTableRules.Value = new List<TableRuleId>();
            int nextMatchNumber = gameState.currentMatch.Value + 1;
            if (nextMatchNumber > GetMatchesPerAnte())
            {
                gameState.lastAnteResult.Value = Result.Win;
                gameState.anteState.Value = AnteState.AnteEnded;
            }
            else
            {
                gameState.currentMatch.Value = nextMatchNumber;
                gameState.anteState.Value = AnteState.StartingNewMatch;
            }
        }
    }

    void OnDestroy()
    {
        CancelInvoke(nameof(BeginTableRuleSelection));
        if (gameState != null)
        {
            gameState.runState.RemoveListener(OnRunStateChanged);
            gameState.matchState.RemoveListener(OnMatchStateChanged);
        }

        if (gameEvents != null)
        {
            gameEvents.opponentDefeatComplete.RemoveListener(OnOpponentDefeatComplete);
            gameEvents.tableRuleSelectionRequest.RemoveListener(OnTableRuleSelectionRequest);
        }
    }

    int GetMatchesPerAnte()
    {
        const int defaultMatchesPerAnte = 5;
        if (gameRules == null || gameRules.matchesPerAnte.Value <= 0)
            return defaultMatchesPerAnte;

        return gameRules.matchesPerAnte.Value;
    }

    List<TableRuleDefinition> GetTableRuleDefinitions()
    {
        if (gameRules == null || gameRules.tableRules.Value == null)
            return new List<TableRuleDefinition>();

        return gameRules.tableRules.Value;
    }

    bool IsRuleAvailable(TableRuleDefinition definition)
    {
        if (definition == null || !definition.enabled)
            return false;
        if (definition.effect != TableRuleEffect.AddDice)
            return true;
        if (gameAssets == null)
            return false;

        return GetDiePrefab(definition.dieSides) != null;
    }

    GameObject GetDiePrefab(DieSides sides)
    {
        if (gameAssets == null)
            return null;

        return sides switch
        {
            DieSides.D4 => gameAssets.dice_4,
            DieSides.D6 => gameAssets.dice_6,
            DieSides.D8 => gameAssets.dice_8,
            DieSides.D10 => gameAssets.dice_10,
            DieSides.D12 => gameAssets.dice_12,
            DieSides.D20 => gameAssets.dice_20,
            _ => null
        };
    }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
    protected override void Update()
    {
        base.Update();
        if (gameState == null || gameState.matchState.Value != MatchState.TableRuleSelection)
            return;

        int index = -1;
        if (Pressed(KeyCode.Alpha1, Key.Digit1)) index = 0;
        else if (Pressed(KeyCode.Alpha2, Key.Digit2)) index = 1;
        else if (Pressed(KeyCode.Alpha3, Key.Digit3)) index = 2;

        List<TableRuleId> offer = gameState.offeredTableRules.Value;
        if (index >= 0 && offer != null && index < offer.Count)
            OnTableRuleSelectionRequest(offer[index]);
    }

    static bool Pressed(KeyCode legacyKey, Key newKey)
    {
#if ENABLE_INPUT_SYSTEM
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null && keyboard[newKey].wasPressedThisFrame)
            return true;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(legacyKey))
            return true;
#endif
        return false;
    }
#endif
}
