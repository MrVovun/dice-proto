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
    public class RoundResult
    {
        public int playerTotal;
        public int opponentTotal;
        public bool playerBust;
        public bool opponentBust;
        public int playerDiceCount;
        public int opponentDiceCount;
    }
    public BlackboardEvent<RoundResult> rollResult = new BlackboardEvent<RoundResult>();

    /// <summary>Raised when an opponent is chosen.</summary>
    public BlackboardEvent<OpponentId> opponentChosen = new BlackboardEvent<OpponentId>();

    /// <summary>Raised when a round begins (RoundDeclaration).</summary>
    public BlackboardEvent<int> roundStart = new BlackboardEvent<int>();
    public BlackboardEvent shopOpenRequest = new BlackboardEvent();
    public BlackboardEvent shopCloseRequest = new BlackboardEvent();
    public BlackboardEvent playerDefeat = new BlackboardEvent();
}
