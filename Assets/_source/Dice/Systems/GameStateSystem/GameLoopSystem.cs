using UnityEngine;

public class GameLoopSystem : SystemBase<BB_Dummy>
{
    BB_GameState gameState;

    protected override void Awake()
    {
        base.Awake();
        gameState = GetBlackboard(DiceBlackboards.GameState) as BB_GameState;
    }

    // GameLoop is now driven by MainMenuSystem / UI.
}
