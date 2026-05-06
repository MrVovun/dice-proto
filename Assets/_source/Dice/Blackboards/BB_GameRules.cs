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
}
