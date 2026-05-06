using System;
using UnityEngine;

public class UIPlaying : MonoBehaviour
{
    [SerializeField] BB_UIState uiState;
    [SerializeField] BB_GameState gameState;

    bool shoppingActive;
    GlobalUIState currentGlobalState;

    private void Awake()
    {
        gameState = gameState.runtimeCopy as BB_GameState;
        uiState = uiState.runtimeCopy as BB_UIState;

        uiState.globalUiState.AddListenerAndUpdate(OnGlobalUIStateChanged);
        gameState.matchState.AddListener(OnMatchStateChanged);
        gameObject.SetActive(false);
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

    private void UpdateVisibility()
    {
        bool shouldShow = currentGlobalState == GlobalUIState.Playing && !shoppingActive;
        gameObject.SetActive(shouldShow);
    }
}
