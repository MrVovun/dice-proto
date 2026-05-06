using UnityEngine;
using UnityEngine.UI;

public class UIMainMenu : MonoBehaviour
{
    [SerializeField] BB_UIState uiState;
    [SerializeField] BB_GameState gameState;
    [SerializeField] MainMenuSystem menuSystem;
    [SerializeField] Button startButton;
    bool menuActive;
    bool cachedCursorVisible;
    CursorLockMode cachedCursorLock;

    void Awake()
    {
        uiState = uiState.runtimeCopy as BB_UIState;
        gameState = gameState.runtimeCopy as BB_GameState;

        if (uiState)
            uiState.globalUiState.AddListenerAndUpdate(OnGlobalUIStateChanged);

        if (startButton && menuSystem)
            startButton.onClick.AddListener(menuSystem.StartGame);
    }

    void OnGlobalUIStateChanged(GlobalUIState state)
    {
        bool show = state == GlobalUIState.MainMenu;
        gameObject.SetActive(show);

        if (show && !menuActive)
        {
            cachedCursorVisible = Cursor.visible;
            cachedCursorLock = Cursor.lockState;
            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;
            menuActive = true;
        }
        else if (!show && menuActive)
        {
            Cursor.visible = cachedCursorVisible;
            Cursor.lockState = cachedCursorLock;
            menuActive = false;
        }
    }
}
