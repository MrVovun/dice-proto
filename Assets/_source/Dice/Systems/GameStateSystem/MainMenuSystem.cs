using UnityEngine;

/// <summary>
/// Handles entering/leaving the main menu and exposes a StartGame entry point for UI buttons.
/// </summary>
public class MainMenuSystem : SystemBase<BB_Dummy>
{
    const int DefaultStartingCurrency = 10;

    BB_GameState gameState;
    BB_UIState uiState;
    BB_GameEvents gameEvents;

    [SerializeField] float returnToMenuDelay = 2f;

    protected override void Awake()
    {
        base.Awake();
        gameState = GetBlackboard(DiceBlackboards.GameState) as BB_GameState;
        uiState = GetBlackboard(DiceBlackboards.UIState) as BB_UIState;
        gameEvents = GetBlackboard(DiceBlackboards.GameEvents) as BB_GameEvents;

        if (gameState != null)
        {
            gameState.matchState.AddListener(OnMatchStateChanged);
            // Ensure we start in the menu
            using (gameState.Scope(this))
            {
                gameState.gameLoopState.Value = GameLoopState.Menu;
                gameState.matchState.Value = MatchState.MatchStarted;
                gameState.runState.Value = RunState.WaitingToStartRun;
            }
        }

        if (gameEvents != null)
            gameEvents.playerDefeat.AddListener(OnPlayerDefeat);

        if (uiState != null)
        {
            using (uiState.Scope(this))
            {
                uiState.globalUiState.Value = GlobalUIState.MainMenu;
            }
        }
    }

    public void StartGame()
    {
        CancelInvoke(nameof(ReturnToMenu));

        if (gameState == null)
            return;

        using (gameState.Scope(this))
        {
            gameState.gameLoopState.Value = GameLoopState.Playing;
            gameState.runState.Value = RunState.WaitingToStartRun;
            gameState.currentAnte.Value = 1;
            gameState.currentMatch.Value = 1;
            gameState.matchState.Value = MatchState.MatchStarted;
            gameState.matchState.Value = MatchState.RoundStart;
            gameState.matchState.Value = MatchState.RoundDeclaration;
            gameState.currentCurrency.Value = GetStartingCurrency();
        }

        if (uiState != null)
        {
            using (uiState.Scope(this))
            {
                uiState.globalUiState.Value = GlobalUIState.Playing;
            }
        }
    }

    void OnMatchStateChanged(MatchState state)
    {
        if (state == MatchState.MatchEnded && gameState != null && gameState.lastMatchResult.Value == Result.Loss)
        {
            // If no animation event source is present, keep a delayed fallback.
            if (gameEvents == null)
                Invoke(nameof(ReturnToMenu), returnToMenuDelay);
        }
    }

    void OnPlayerDefeat()
    {
        if (gameState == null)
            return;

        if (gameState.matchState.Value != MatchState.MatchEnded || gameState.lastMatchResult.Value != Result.Loss)
            return;

        ReturnToMenu();
    }

    void ReturnToMenu()
    {
        CancelInvoke(nameof(ReturnToMenu));

        if (gameState == null)
            return;

        using (gameState.Scope(this))
        {
            gameState.gameLoopState.Value = GameLoopState.Menu;
            gameState.runState.Value = RunState.WaitingToStartRun;
            gameState.currentAnte.Value = 1;
            gameState.currentMatch.Value = 1;
            gameState.matchState.Value = MatchState.MatchStarted;
            gameState.playerRoundWins.Value = 0;
            gameState.opponentRoundWins.Value = 0;
            gameState.currentRound.Value = 1;
            gameState.currentCurrency.Value = GetStartingCurrency();
        }

        if (uiState != null)
        {
            using (uiState.Scope(this))
            {
                uiState.globalUiState.Value = GlobalUIState.MainMenu;
            }
        }
    }

    int GetStartingCurrency()
    {
        if (gameState == null)
            return DefaultStartingCurrency;

        int configured = gameState.startingCurrency.Value;
        return configured >= 0 ? configured : DefaultStartingCurrency;
    }
}
