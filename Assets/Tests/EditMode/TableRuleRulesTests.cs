using System;
using System.Collections.Generic;
using NUnit.Framework;

public sealed class TableRuleRulesTests
{
    [Test]
    public void BuildOffer_IsUnique_AndAlwaysContainsUnownedChoice()
    {
        var definitions = new List<TableRuleDefinition>
        {
            Rule(TableRuleId.Raise, TableRuleEffect.MinimumDeclaration),
            Rule(TableRuleId.Pass, TableRuleEffect.MaximumDeclaration),
            Rule(TableRuleId.Quickie, TableRuleEffect.MatchRoundLimit, 1),
            Rule(TableRuleId.OnTheHouse, TableRuleEffect.AddToEveryDie, 1)
        };
        var owned = new List<TableRuleId>
        {
            TableRuleId.Raise,
            TableRuleId.Pass,
            TableRuleId.Quickie
        };

        List<TableRuleId> offer = TableRuleRules.BuildOffer(
            definitions, owned, 3, new Random(7));

        Assert.That(offer, Has.Count.EqualTo(3));
        Assert.That(new HashSet<TableRuleId>(offer), Has.Count.EqualTo(3));
        Assert.That(offer, Does.Contain(TableRuleId.OnTheHouse));
    }

    [Test]
    public void ApplyScoreRules_KeepsBustLocked_AndAppliesAdditionBeforeMultiplier()
    {
        var definitions = new List<TableRuleDefinition>
        {
            Rule(TableRuleId.OnTheHouse, TableRuleEffect.AddToEveryDie, 1),
            Rule(TableRuleId.DoubleTrouble, TableRuleEffect.MultiplyEveryDie, 2)
        };
        var owned = new List<TableRuleId>
        {
            TableRuleId.DoubleTrouble,
            TableRuleId.OnTheHouse
        };
        int playerTotal = 0;
        int opponentTotal = 5;

        TableRuleRules.ApplyScoreRules(
            ref playerTotal, ref opponentTotal,
            true, false,
            2, 2,
            definitions, owned);

        Assert.That(playerTotal, Is.Zero, "A score rule must not rescue a bust.");
        Assert.That(opponentTotal, Is.EqualTo(14), "(5 + two dice * 1) * 2");
    }

    [Test]
    public void DeclarationRange_UsesPreviousCount_AndNeverDropsBelowOne()
    {
        var definitions = new List<TableRuleDefinition>
        {
            Rule(TableRuleId.Raise, TableRuleEffect.MinimumDeclaration),
            Rule(TableRuleId.Pass, TableRuleEffect.MaximumDeclaration)
        };
        var owned = new List<TableRuleId> { TableRuleId.Raise, TableRuleId.Pass };

        TableRuleRules.GetDeclarationRange(3, 6, definitions, owned, out int minimum, out int maximum);
        Assert.That(minimum, Is.EqualTo(3));
        Assert.That(maximum, Is.EqualTo(3));

        TableRuleRules.GetDeclarationRange(0, 0, definitions, owned, out minimum, out maximum);
        Assert.That(minimum, Is.EqualTo(1));
        Assert.That(maximum, Is.EqualTo(1));
    }

    [Test]
    public void MatchLength_LatestAcquiredRuleWins()
    {
        var definitions = new List<TableRuleDefinition>
        {
            Rule(TableRuleId.LongRun, TableRuleEffect.MatchRoundLimit, 5),
            Rule(TableRuleId.Quickie, TableRuleEffect.MatchRoundLimit, 1)
        };

        Assert.That(
            TableRuleRules.GetWinsRequired(2, definitions,
                new List<TableRuleId> { TableRuleId.LongRun, TableRuleId.Quickie }),
            Is.EqualTo(1));
        Assert.That(
            TableRuleRules.GetWinsRequired(2, definitions,
                new List<TableRuleId> { TableRuleId.Quickie, TableRuleId.LongRun }),
            Is.EqualTo(3));
    }

    static TableRuleDefinition Rule(TableRuleId id, TableRuleEffect effect, int value = 1)
    {
        return new TableRuleDefinition
        {
            id = id,
            enabled = true,
            displayName = id.ToString(),
            effect = effect,
            value = value
        };
    }
}
