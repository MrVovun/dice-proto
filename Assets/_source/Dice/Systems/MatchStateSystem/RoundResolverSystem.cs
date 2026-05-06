using UnityEngine;

/// <summary>
/// Resolves round results from dice roll data, updates match state and counters.
/// </summary>
public class RoundResolverSystem : SystemBase<BB_Dummy>
{
    const int DefaultRoundWinReward = 3;
    const int DefaultRoundLossReward = 1;
    const int DefaultMatchWinBonus = 5;

    BB_GameState gameState;
    BB_GameEvents gameEvents;

    protected override void Awake()
    {
        base.Awake();
        gameState = GetBlackboard(DiceBlackboards.GameState) as BB_GameState;
        gameEvents = GetBlackboard(DiceBlackboards.GameEvents) as BB_GameEvents;

        if (gameEvents != null)
        {
            gameEvents.rollResult.AddListener(OnRollResult);
        }
    }

    void OnRollResult(BB_GameEvents.RoundResult result)
    {
        if (gameState == null || result == null)
            return;

        using (gameState.Scope(this))
        {
            bool tie = (result.playerBust && result.opponentBust) || result.playerTotal == result.opponentTotal;
            if (tie)
            {
                gameState.currentRound.Value += 1;
                gameState.matchState.Value = MatchState.RoundDeclaration;
                return;
            }

            bool playerWinsRound = false;
            if (result.playerBust)
                playerWinsRound = false;
            else if (result.opponentBust)
                playerWinsRound = true;
            else
                playerWinsRound = result.playerTotal > result.opponentTotal;

            int rewardModifier = GetCurrencyRewardModifier();
            int roundReward = playerWinsRound ? GetRoundWinReward() : GetRoundLossReward();
            roundReward = Mathf.Max(0, roundReward + rewardModifier);
            if (roundReward > 0)
                gameState.currentCurrency.Value += roundReward;

            if (playerWinsRound)
                gameState.playerRoundWins.Value += 1;
            else
                gameState.opponentRoundWins.Value += 1;

            bool matchEnded = gameState.playerRoundWins.Value >= 2 || gameState.opponentRoundWins.Value >= 2;

            gameState.matchState.Value = MatchState.RoundEnd;

            if (matchEnded)
            {
                if (playerWinsRound)
                {
                    int matchBonus = GetMatchWinBonus();
                    matchBonus = Mathf.Max(0, matchBonus + rewardModifier);
                    if (matchBonus > 0)
                        gameState.currentCurrency.Value += matchBonus;
                }

                gameState.lastMatchResult.Value = playerWinsRound ? Result.Win : Result.Loss;
                gameState.matchState.Value = MatchState.MatchEnded;
            }
            else
            {
                gameState.currentRound.Value += 1;
                gameState.matchState.Value = MatchState.Shopping;

                if (gameEvents != null)
                {
                    using (gameEvents.Scope(this))
                        gameEvents.shopOpenRequest.Invoke(this);
                }
            }
        }
    }

    int GetRoundWinReward()
    {
        if (gameState == null)
            return DefaultRoundWinReward;

        int configured = gameState.roundWinReward.Value;
        return configured >= 0 ? configured : DefaultRoundWinReward;
    }

    int GetRoundLossReward()
    {
        if (gameState == null)
            return DefaultRoundLossReward;

        int configured = gameState.roundLossReward.Value;
        return configured >= 0 ? configured : DefaultRoundLossReward;
    }

    int GetMatchWinBonus()
    {
        if (gameState == null)
            return DefaultMatchWinBonus;

        int configured = gameState.matchWinBonus.Value;
        return configured >= 0 ? configured : DefaultMatchWinBonus;
    }

    int GetCurrencyRewardModifier()
    {
        if (gameState == null)
            return 0;

        return gameState.currencyRewardModifier.Value;
    }
}
