using UnityEngine;
using UnityEngine.UI;

public class UIDeclaration : MonoBehaviour
{
    [SerializeField] BB_GameState gameState;
    [SerializeField] BB_UIState uiState;
    [SerializeField] BB_CameraState cameraState;
    [SerializeField] PlayerDiceSelectionSystem playerDiceSelectionSystem;
    [SerializeField] Button btn_declare;

    PlayingUIState currentPlayingUIState;
    bool tableRuleSelectionActive;

    private void Awake()
    {
        uiState = uiState.runtimeCopy as BB_UIState;
        gameState = gameState.runtimeCopy as BB_GameState;
        cameraState = cameraState ? cameraState.runtimeCopy as BB_CameraState : null;

        uiState.playingUIState.AddListenerAndUpdate(OnPlayingUIStateChanged);
        gameState.matchState.AddListenerAndUpdate(OnMatchStateChanged);
        btn_declare.onClick.AddListener(ClickDeclare);
    }

    private void ClickDeclare()
    {
        if (cameraState == null || tableRuleSelectionActive)
            return;

        using (cameraState.Scope(this))
        {
            cameraState.cameraState.Value = CameraState.LockedOnDiceRoll;
        }
    }

    public void ClickLaunchDice()
    {
        if (tableRuleSelectionActive)
            return;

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
        currentPlayingUIState = state;
        UpdateVisibility();
    }

    void OnMatchStateChanged(MatchState state)
    {
        tableRuleSelectionActive = state == MatchState.TableRuleSelection;
        UpdateVisibility();
    }

    void UpdateVisibility()
    {
        gameObject.SetActive(
            currentPlayingUIState == PlayingUIState.Declaration &&
            !tableRuleSelectionActive);
    }

    void OnDestroy()
    {
        if (uiState != null)
            uiState.playingUIState.RemoveListener(OnPlayingUIStateChanged);
        if (gameState != null)
            gameState.matchState.RemoveListener(OnMatchStateChanged);
        if (btn_declare != null)
            btn_declare.onClick.RemoveListener(ClickDeclare);
    }
}
