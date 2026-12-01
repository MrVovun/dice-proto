using NUnit.Framework;

public class RoundRulesTests
{
    [TestCase(12, 10, false, false, RoundOutcome.PlayerWin)]
    [TestCase(8, 10, false, false, RoundOutcome.OpponentWin)]
    [TestCase(10, 10, false, false, RoundOutcome.Tie)]
    [TestCase(22, 8, true, false, RoundOutcome.OpponentWin)]
    [TestCase(8, 22, false, true, RoundOutcome.PlayerWin)]
    [TestCase(22, 22, true, false, RoundOutcome.OpponentWin)]
    [TestCase(22, 23, true, true, RoundOutcome.Tie)]
    public void Evaluate_ReturnsExpectedOutcome(
        int playerTotal,
        int opponentTotal,
        bool playerBust,
        bool opponentBust,
        RoundOutcome expected)
    {
        Assert.That(
            RoundRules.Evaluate(playerTotal, opponentTotal, playerBust, opponentBust),
            Is.EqualTo(expected));
    }

    [TestCase(0, 0)]
    [TestCase(1, 1)]
    [TestCase(2, 2)]
    [TestCase(3, 3)]
    [TestCase(8, 3)]
    public void GetPayoutMultiplier_UsesRiskTier(int diceCount, int expected)
    {
        Assert.That(RoundRules.GetPayoutMultiplier(diceCount), Is.EqualTo(expected));
    }

    [TestCase(3, 0, 1, 3)]
    [TestCase(3, 0, 2, 6)]
    [TestCase(3, 1, 3, 12)]
    [TestCase(1, -5, 3, 0)]
    public void CalculateWinPayout_AppliesModifierAndRiskMultiplier(
        int baseReward,
        int modifier,
        int diceCount,
        int expected)
    {
        Assert.That(
            RoundRules.CalculateWinPayout(baseReward, modifier, diceCount),
            Is.EqualTo(expected));
    }

    [TestCase(1, 1, false)]
    [TestCase(2, 0, true)]
    [TestCase(0, 2, true)]
    public void IsMatchComplete_RequiresTwoWins(int playerWins, int opponentWins, bool expected)
    {
        Assert.That(RoundRules.IsMatchComplete(playerWins, opponentWins), Is.EqualTo(expected));
    }
}
