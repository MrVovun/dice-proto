using System.Collections.Generic;
using BlackboardSource;
using UnityEngine;

[CreateAssetMenu(fileName = "GameState", menuName = "_Dice/Blackboard/GameState", order = -1000)]
public class BB_GameState : BlackboardSource.Blackboard
{
    public BlackboardValue<GameLoopState> gameLoopState = new BlackboardValue<GameLoopState>();
    public BlackboardValue<RunState> runState = new BlackboardValue<RunState>();
    public BlackboardValue<Result> lastRunResult = new BlackboardValue<Result>();
    public BlackboardValue<AnteState> anteState = new BlackboardValue<AnteState>();
    public BlackboardValue<Result> lastAnteResult = new BlackboardValue<Result>();
    public BlackboardValue<int> currentAnte = new BlackboardValue<int>();

    public BlackboardValue<MatchState> matchState = new BlackboardValue<MatchState>();
    public BlackboardValue<Result> lastMatchResult = new BlackboardValue<Result>();
    public BlackboardValue<int> currentMatch = new BlackboardValue<int>();
    public BlackboardValue<int> currentRound = new BlackboardValue<int>();
    public BlackboardValue<int> playerRoundWins = new BlackboardValue<int>();
    public BlackboardValue<int> opponentRoundWins = new BlackboardValue<int>();
    public BlackboardValue<int> previousDeclarationCount = new BlackboardValue<int>();

    public BlackboardValue<bool> tableRuleSelectionRequired = new BlackboardValue<bool>();
    public BlackboardValue<List<TableRuleId>> offeredTableRules = new BlackboardValue<List<TableRuleId>>();
    public BlackboardValue<List<TableRuleId>> ownedTableRules = new BlackboardValue<List<TableRuleId>>();
    public BlackboardValue<OpponentId> nextOpponentOverride = new BlackboardValue<OpponentId>();

    public BlackboardValue<int> startingCurrency = new BlackboardValue<int>();
    public BlackboardValue<int> currentCurrency = new BlackboardValue<int>();
    public BlackboardValue<int> roundWinReward = new BlackboardValue<int>();
    public BlackboardValue<int> roundLossReward = new BlackboardValue<int>();
    public BlackboardValue<int> matchWinBonus = new BlackboardValue<int>();
    public BlackboardValue<int> shopRefreshCost = new BlackboardValue<int>();

    public BlackboardValue<int> currentDifficultyTier = new BlackboardValue<int>();
    public BlackboardValue<int> opponentBaseDiceCount = new BlackboardValue<int>();
    public BlackboardValue<int> opponentSkillDiceBonus = new BlackboardValue<int>();
    public BlackboardValue<int> opponentDiceCountOffset = new BlackboardValue<int>();
    public BlackboardValue<int> opponentMinDiceCount = new BlackboardValue<int>();
    public BlackboardValue<int> opponentMaxDiceCount = new BlackboardValue<int>();
    public BlackboardValue<int> currencyRewardModifier = new BlackboardValue<int>();
    public BlackboardValue<int> shopRefreshCostModifier = new BlackboardValue<int>();

    public BlackboardEvent playerFinishedDeclaring = new BlackboardEvent();
    public BlackboardEvent diceRollComplete = new BlackboardEvent();

    public BlackboardValue<List<BaseDie>> playerSelectedDice = new BlackboardValue<List<BaseDie>>(); 
    public BlackboardValue<List<BaseDie>> opponentSelectedDice = new BlackboardValue<List<BaseDie>>();
}
