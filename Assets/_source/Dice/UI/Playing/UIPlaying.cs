using System;
using UnityEngine;

public class UIPlaying : MonoBehaviour
{
    [SerializeField] BB_UIState uiState;
    [SerializeField] BB_GameState gameState;

    bool shoppingActive;
    bool gameplayHudHidden;
    GlobalUIState currentGlobalState;

    private void Awake()
    {
        gameState = gameState.runtimeCopy as BB_GameState;
        uiState = uiState.runtimeCopy as BB_UIState;

        uiState.globalUiState.AddListenerAndUpdate(OnGlobalUIStateChanged);
        uiState.gameplayHudHidden.AddListenerAndUpdate(OnGameplayHudHiddenChanged);
        gameState.matchState.AddListener(OnMatchStateChanged);
        gameObject.SetActive(false);
        UpdateVisibility();
    }

    private void OnGlobalUIStateChanged(GlobalUIState state)
    {
        currentGlobalState = state;
        UpdateVisibility();
    }

    private void OnMatchStateChanged(MatchState state)
    {
        shoppingActive = state == MatchState.Shopping;
        UpdateVisibility();
    }

    private void OnGameplayHudHiddenChanged(bool hidden)
    {
        gameplayHudHidden = hidden;
        UpdateVisibility();
    }

    private void UpdateVisibility()
    {
        bool shouldShow = currentGlobalState == GlobalUIState.Playing &&
                          !shoppingActive &&
                          !gameplayHudHidden;
        gameObject.SetActive(shouldShow);
    }

    private void OnDestroy()
    {
        if (uiState != null)
        {
            uiState.globalUiState.RemoveListener(OnGlobalUIStateChanged);
            uiState.gameplayHudHidden.RemoveListener(OnGameplayHudHiddenChanged);
        }

        if (gameState != null)
            gameState.matchState.RemoveListener(OnMatchStateChanged);
    }
}
