using System.Collections.Generic;
using BlackboardSource;
using UnityEngine;

[CreateAssetMenu(fileName = "GameEvents", menuName = "_Dice/Blackboard/GameEvents", order = -1000)]
public class BB_GameEvents : Blackboard
{
    [System.Serializable]
    public class RollDiceRequest
    {
        public List<BaseDie> playerDice = new List<BaseDie>();
        public List<BaseDie> opponentDice = new List<BaseDie>();
        public List<int> desiredPlayerValues = new List<int>();
        public List<int> desiredOpponentValues = new List<int>();
        public bool useDesiredOutcome;
    }
    public BlackboardEvent<RollDiceRequest> rollDiceRequest = new BlackboardEvent<RollDiceRequest>();

    [System.Serializable]
    public class DieScoreResult
    {
        public BaseDie die;
        public bool isPlayer;
        public int rolledValue;
        public int resolvedValue;
    }

    [System.Serializable]
    public class ScoreContribution
    {
        public bool isPlayer;
        public int amount;
        public string source;
        public BaseDie anchorDie;
    }

    [System.Serializable]
    public class RoundResult
    {
        public int playerTotal;
        public int opponentTotal;
        public bool playerBust;
        public bool opponentBust;
        public int playerDiceCount;
        public int opponentDiceCount;
        public int playerUpgradeScoreBonus;
        public int playerUpgradeCurrencyBonus;
        public List<int> playerValues = new List<int>();
        public List<int> opponentValues = new List<int>();
        public List<DieScoreResult> diceResults = new List<DieScoreResult>();
        public List<ScoreContribution> scoreContributions = new List<ScoreContribution>();
    }
    public BlackboardEvent<RoundResult> rollResult = new BlackboardEvent<RoundResult>();
    /// <summary>Raised after every post-roll modifier has been applied and the final totals are ready to present.</summary>
    public BlackboardEvent<RoundResult> roundScoreReady = new BlackboardEvent<RoundResult>();
    /// <summary>Raised after the configured score-presentation window, immediately before round progression.</summary>
    public BlackboardEvent roundScorePresentationComplete = new BlackboardEvent();

    /// <summary>Raised once after run state has been reset and before the first ante starts.</summary>
    public BlackboardEvent runStarted = new BlackboardEvent();

    /// <summary>Raised once when a run reaches its terminal win or loss state.</summary>
    public BlackboardEvent<Result> runEnded = new BlackboardEvent<Result>();

    /// <summary>Raised when an opponent is chosen.</summary>
    public BlackboardEvent<OpponentId> opponentChosen = new BlackboardEvent<OpponentId>();

    /// <summary>Raised when a round begins (RoundDeclaration).</summary>
    public BlackboardEvent<int> roundStart = new BlackboardEvent<int>();
    public BlackboardEvent shopOpenRequest = new BlackboardEvent();
    public BlackboardEvent shopCloseRequest = new BlackboardEvent();
    /// <summary>Raised after a defeated opponent's execution animation has finished.</summary>
    public BlackboardEvent opponentDefeatComplete = new BlackboardEvent();
    /// <summary>Raised exactly once when a won match commits its persistent opponent-defeat progression.</summary>
    public BlackboardEvent opponentDefeatProgression = new BlackboardEvent();
    public BlackboardEvent playerDefeat = new BlackboardEvent();

    /// <summary>UI/input asks to acquire one of the currently offered table rules.</summary>
    public BlackboardEvent<TableRuleId> tableRuleSelectionRequest = new BlackboardEvent<TableRuleId>();
    /// <summary>Raised after a valid table rule is acquired.</summary>
    public BlackboardEvent<TableRuleId> tableRuleSelected = new BlackboardEvent<TableRuleId>();
    /// <summary>Raised with a player-facing reason when a table-rule choice is invalid.</summary>
    public BlackboardEvent<string> tableRuleSelectionRejected = new BlackboardEvent<string>();
}
