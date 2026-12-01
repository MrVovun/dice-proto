using System;

public enum RoundOutcome
{
    Tie,
    PlayerWin,
    OpponentWin
}

/// <summary>Deterministic round and payout rules, kept independent from Unity state.</summary>
public static class RoundRules
{
    public const int WinsRequired = 2;

    public static RoundOutcome Evaluate(
        int playerTotal,
        int opponentTotal,
        bool playerBust,
        bool opponentBust)
    {
        if (playerBust && opponentBust)
            return RoundOutcome.Tie;
        if (playerBust)
            return RoundOutcome.OpponentWin;
        if (opponentBust)
            return RoundOutcome.PlayerWin;
        if (playerTotal == opponentTotal)
            return RoundOutcome.Tie;

        return playerTotal > opponentTotal
            ? RoundOutcome.PlayerWin
            : RoundOutcome.OpponentWin;
    }

    public static int GetPayoutMultiplier(int playerDiceCount)
    {
        if (playerDiceCount <= 0)
            return 0;
        if (playerDiceCount == 1)
            return 1;
        if (playerDiceCount == 2)
            return 2;

        return 3;
    }

    public static int CalculateWinPayout(int baseReward, int rewardModifier, int playerDiceCount)
    {
        int adjustedReward = Math.Max(0, baseReward + rewardModifier);
        return adjustedReward * GetPayoutMultiplier(playerDiceCount);
    }

    public static bool IsMatchComplete(int playerWins, int opponentWins, int winsRequired = WinsRequired)
    {
        int target = Math.Max(1, winsRequired);
        return playerWins >= target || opponentWins >= target;
    }
}
