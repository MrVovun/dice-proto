using UnityEngine;

public class AnteStateSystem : SystemBase<BB_Dummy>
{
    BB_GameState gameState;
    BB_GameRules gameRules;
    BB_GameEvents gameEvents;

    [SerializeField] float opponentDefeatFallbackDelay = 8f;
    bool waitingForOpponentDefeat;

    protected override void Awake()
    {
        base.Awake();
        gameState = GetBlackboard(DiceBlackboards.GameState) as BB_GameState;
        gameRules = GetBlackboard(DiceBlackboards.GameRules) as BB_GameRules;
        gameEvents = GetBlackboard(DiceBlackboards.GameEvents) as BB_GameEvents;

        gameState.runState.AddListener(OnRunStateChanged);
        gameState.matchState.AddListener(OnMatchStateChanged);
        if (gameEvents != null)
            gameEvents.opponentDefeatComplete.AddListener(OnOpponentDefeatComplete);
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
                        CancelInvoke(nameof(CompleteWinningMatch));
                        Invoke(nameof(CompleteWinningMatch), Mathf.Max(0.1f, opponentDefeatFallbackDelay));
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

        CompleteWinningMatch();
    }

    void CompleteWinningMatch()
    {
        CancelInvoke(nameof(CompleteWinningMatch));
        if (!waitingForOpponentDefeat || gameState == null)
            return;

        waitingForOpponentDefeat = false;
        if (gameState.matchState.Value != MatchState.MatchEnded ||
            gameState.lastMatchResult.Value != Result.Win)
            return;

        using (gameState.Scope(this))
        {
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
        CancelInvoke(nameof(CompleteWinningMatch));
        if (gameState != null)
        {
            gameState.runState.RemoveListener(OnRunStateChanged);
            gameState.matchState.RemoveListener(OnMatchStateChanged);
        }

        if (gameEvents != null)
            gameEvents.opponentDefeatComplete.RemoveListener(OnOpponentDefeatComplete);
    }

    int GetMatchesPerAnte()
    {
        const int defaultMatchesPerAnte = 5;
        if (gameRules == null || gameRules.matchesPerAnte.Value <= 0)
            return defaultMatchesPerAnte;

        return gameRules.matchesPerAnte.Value;
    }
}
