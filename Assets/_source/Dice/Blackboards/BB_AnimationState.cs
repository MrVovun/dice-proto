using BlackboardSource;
using UnityEngine;

[CreateAssetMenu(fileName = "AnimationState", menuName = "_Dice/Blackboard/AnimationState", order = -1000)]
public class BB_AnimationState : Blackboard
{
    public BlackboardValue<OpponentId> currentOpponent = new BlackboardValue<OpponentId>();
    public BlackboardEvent<string> opponentAnimationRequest = new BlackboardEvent<string>();
}
