using UnityEngine;

public class RunLoopSystem : SystemBase<BB_Dummy>
{
    BB_GameState gameState;
    BB_GameEvents gameEvents;

    protected override void Awake()
    {
        base.Awake();
        gameState = GetBlackboard(DiceBlackboards.GameState) as BB_GameState;
        gameEvents = GetBlackboard(DiceBlackboards.GameEvents) as BB_GameEvents;

        if (gameState == null)
            return;

        gameState.gameLoopState.AddListener(OnGameLoopStateChanged);
        gameState.anteState.AddListener(OnAnteStateChanged);
    }

    private void OnAnteStateChanged(AnteState state)
    {
        switch (state)
        {
            case AnteState.NewAnteStarted:
                break;
            case AnteState.IntroductionStarted:
                break;
            case AnteState.Preparation:
                break;
            case AnteState.StartingNewMatch:
                break;
            case AnteState.AnteEnded:
                Result result = gameState.lastAnteResult.Value;
                using (gameState.Scope(this))
                {
                    gameState.lastRunResult.Value = result;
                    gameState.runState.Value = RunState.RunEnded;
                }

                if (gameEvents != null)
                {
                    using (gameEvents.Scope(this))
                        gameEvents.runEnded.Invoke(result, this);
                }
                break;
            default:
                break;
        }
    }

    private void OnGameLoopStateChanged(GameLoopState state)
    {
        switch (state)
        {
            case GameLoopState.Menu:
                break;
            case GameLoopState.Playing:
                if (gameState.runState.Value == RunState.WaitingToStartRun)
                {
                    if (gameEvents != null)
                    {
                        using (gameEvents.Scope(this))
                            gameEvents.runStarted.Invoke(this);
                    }

                    using (gameState.Scope(this))
                    {
                        gameState.runState.Value = RunState.NewRunStarted;
                        gameState.runState.Value = RunState.RunInProgress;
                    }
                }
                break;
            case GameLoopState.Paused:
                break;
            default:
                break;
        }
    }
}
