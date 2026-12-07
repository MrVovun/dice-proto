using System.Collections.Generic;
using NUnit.Framework;

public class RoundModifierRulesTests
{
    [Test]
    public void EmergencyIgnore_RemovesFirstOneOncePerMatch()
    {
        var state = new RoundModifierState();
        var effects = new List<GameplayItemEffect> { GameplayItemEffect.EmergencyIgnore };
        var first = Result(new[] { 1, 5 }, new[] { 3, 3 });

        RoundModifierRules.ApplyPassivePills(first, effects, state);

        Assert.That(first.playerBust, Is.False);
        Assert.That(first.playerTotal, Is.EqualTo(5));

        var second = Result(new[] { 1, 6 }, new[] { 3, 3 });
        RoundModifierRules.ApplyPassivePills(second, effects, state);
        Assert.That(second.playerBust, Is.True);
    }

    [Test]
    public void EmergencyIgnore_PreservesDieUpgradeScoreBonus()
    {
        var state = new RoundModifierState();
        var effects = new List<GameplayItemEffect> { GameplayItemEffect.EmergencyIgnore };
        var result = Result(new[] { 1, 5 }, new[] { 3, 3 });
        result.playerUpgradeScoreBonus = 2;

        RoundModifierRules.ApplyPassivePills(result, effects, state);

        Assert.That(result.playerBust, Is.False);
        Assert.That(result.playerTotal, Is.EqualTo(7));
    }

    [Test]
    public void CommonScorePills_ApplyAfterBustCheck()
    {
        var result = Result(new[] { 6, 4 }, new[] { 2, 2, 2 });
        var effects = new List<GameplayItemEffect>
        {
            GameplayItemEffect.QuickCount,
            GameplayItemEffect.SixthSense,
            GameplayItemEffect.EvenOddsV2
        };

        RoundModifierRules.ApplyPassivePills(result, effects, new RoundModifierState());

        // Base 10 + quick count 3 + doubled six 6 + two even bonuses 4.
        Assert.That(result.playerTotal, Is.EqualTo(23));
    }

    [Test]
    public void LuckyCigarette_IncreasesWithConsecutiveWinsAndResetsOnLoss()
    {
        var state = new RoundModifierState();
        var effects = new List<GameplayItemEffect> { GameplayItemEffect.LuckyCigarette };

        Assert.That(RoundModifierRules.RecordOutcomeAndGetCurrencyBonus(RoundOutcome.PlayerWin, effects, state), Is.EqualTo(1));
        Assert.That(RoundModifierRules.RecordOutcomeAndGetCurrencyBonus(RoundOutcome.PlayerWin, effects, state), Is.EqualTo(2));
        Assert.That(RoundModifierRules.RecordOutcomeAndGetCurrencyBonus(RoundOutcome.OpponentWin, effects, state), Is.Zero);
        Assert.That(RoundModifierRules.RecordOutcomeAndGetCurrencyBonus(RoundOutcome.PlayerWin, effects, state), Is.EqualTo(1));
    }

    static BB_GameEvents.RoundResult Result(int[] player, int[] opponent)
    {
        var result = new BB_GameEvents.RoundResult()
        {
            playerValues = new List<int>(player),
            opponentValues = new List<int>(opponent),
            playerDiceCount = player.Length,
            opponentDiceCount = opponent.Length
        };

        for (int i = 0; i < player.Length; i++)
        {
            result.playerBust |= player[i] == 1;
            result.playerTotal += player[i];
        }
        for (int i = 0; i < opponent.Length; i++)
        {
            result.opponentBust |= opponent[i] == 1;
            result.opponentTotal += opponent[i];
        }
        if (result.playerBust)
            result.playerTotal = 0;
        if (result.opponentBust)
            result.opponentTotal = 0;
        return result;
    }
}
