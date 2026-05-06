using UnityEngine;
using UnityEngine.UI;

public class UIDeclaration : MonoBehaviour
{
    [SerializeField] BB_GameState gameState;
    [SerializeField] BB_UIState uiState;
    [SerializeField] BB_CameraState cameraState;
    [SerializeField] PlayerDiceSelectionSystem playerDiceSelectionSystem;
    [SerializeField] Button btn_declare;

    private void Awake()
    {
        uiState = uiState.runtimeCopy as BB_UIState;
        gameState = gameState.runtimeCopy as BB_GameState;
        cameraState = cameraState ? cameraState.runtimeCopy as BB_CameraState : null;

        uiState.playingUIState.AddListenerAndUpdate(OnPlayingUIStateChanged);
        OnPlayingUIStateChanged(uiState.playingUIState.Value);
        btn_declare.onClick.AddListener(ClickDeclare);
    }

    private void ClickDeclare()
    {
        if (cameraState == null)
            return;

        using (cameraState.Scope(this))
        {
            cameraState.cameraState.Value = CameraState.LockedOnDiceRoll;
        }
    }

    public void ClickLaunchDice()
    {
        var selectionSystem = GetSelectionSystem();
        if (selectionSystem == null)
            return;

        selectionSystem.LaunchSelectedDiceFromUI();
    }

    PlayerDiceSelectionSystem GetSelectionSystem()
    {
        if (playerDiceSelectionSystem == null)
        {
            playerDiceSelectionSystem = FindFirstObjectByType<PlayerDiceSelectionSystem>();
        }

        return playerDiceSelectionSystem;
    }

    private void OnPlayingUIStateChanged(PlayingUIState state)
    {
        switch (state)
        {
            case PlayingUIState.Declaration:
                gameObject.SetActive(true);
                break;
            case PlayingUIState.DiceRoll:
            case PlayingUIState.Pause:
            default:
                gameObject.SetActive(false);
                break;
        }
    }
}
