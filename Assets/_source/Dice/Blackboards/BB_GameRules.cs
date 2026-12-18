using System.Collections.Generic;
using BlackboardSource;
using UnityEngine;

[CreateAssetMenu(fileName = "GameRules", menuName = "_Dice/Blackboard/GameRules", order = -1000)]
public class BB_GameRules : Blackboard
{
    [System.Serializable]
    public class MatchProfile
    {
        public int difficultyTier = 1;
        public int opponentBaseDiceCount = -1;
        public int opponentDiceCountOffset = 0;
        public int opponentMinDiceCount = 1;
        public int opponentMaxDiceCount = 6;
        public int currencyRewardModifier = 0;
        public int shopRefreshCostModifier = 0;
    }

    public BlackboardValue<int> maxDicesInPlayerHand = new BlackboardValue<int>();
    public BlackboardValue<int> matchesPerAnte = new BlackboardValue<int>();
    public BlackboardValue<OpponentId> firstOpponent = new BlackboardValue<OpponentId>();
    public BlackboardValue<OpponentId> finalOpponent = new BlackboardValue<OpponentId>();
    public BlackboardValue<bool> allowRandomOpponentRepeats = new BlackboardValue<bool>();
    public BlackboardValue<List<OpponentId>> randomOpponentPool = new BlackboardValue<List<OpponentId>>();
    public BlackboardValue<List<MatchProfile>> matchProfiles = new BlackboardValue<List<MatchProfile>>();

    [Header("Opponent Defeat Dice Progression")]
    [Tooltip("When enabled, defeating an opponent permanently adds the configured dice to both the player's roster and the opponent's separate roster for this run.")]
    public BlackboardValue<bool> opponentDefeatDiceProgressionEnabled = new BlackboardValue<bool>();
    [Tooltip("Number of dice added after each defeated opponent. Zero adds nothing.")]
    public BlackboardValue<int> opponentDefeatDiceCount = new BlackboardValue<int>();
    [Tooltip("Type of die added after each defeated opponent.")]
    public BlackboardValue<DieSides> opponentDefeatDieSides = new BlackboardValue<DieSides>();

    [Header("Table Rules")]
    [Tooltip("Number of unique cards shown after every won match.")]
    public BlackboardValue<int> tableRuleOfferCount = new BlackboardValue<int>();
    [Tooltip("Editable table-rule catalog. D8/D10/D12 entries are withheld until their prefabs are assigned in GameAssets.")]
    public BlackboardValue<List<TableRuleDefinition>> tableRules = new BlackboardValue<List<TableRuleDefinition>>();
}
