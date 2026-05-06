using UnityEngine;

/// <summary>
/// Announces round start via GameEvents when entering RoundDeclaration.
/// </summary>
public class RoundAnnouncementSystem : SystemBase<BB_Dummy>
{
    BB_GameState gameState;
    BB_GameEvents gameEvents;

    protected override void Awake()
    {
        base.Awake();
        gameState = GetBlackboard(DiceBlackboards.GameState) as BB_GameState;
        gameEvents = GetBlackboard(DiceBlackboards.GameEvents) as BB_GameEvents;

        if (gameState != null)
        {
            gameState.matchState.AddListener(OnMatchStateChanged);
        }
    }

    void OnMatchStateChanged(MatchState state)
    {
        if (state == MatchState.RoundDeclaration && gameEvents != null)
        {
            using (gameEvents.Scope(this))
            {
                int round = gameState != null ? gameState.currentRound.Value : 1;
                gameEvents.roundStart.Invoke(round, this);
            }
        }
    }
}
