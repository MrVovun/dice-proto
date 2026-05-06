using UnityEngine;
using TMPro;

/// <summary>
/// Shows/hides the shopping UI root based on match state.
/// </summary>
public class UIShopping : MonoBehaviour
{
    [SerializeField] BB_GameState gameState;
    [SerializeField] TMP_Text currencyText;

    void Awake()
    {
        gameState = gameState.runtimeCopy as BB_GameState;
        EnsureCurrencyText();

        if (gameState)
        {
            gameState.matchState.AddListenerAndUpdate(OnMatchStateChanged);
            gameState.currentCurrency.AddListenerAndUpdate(_ => UpdateCurrencyText());
        }
    }

    void OnMatchStateChanged(MatchState state)
    {
        bool shopping = state == MatchState.Shopping;
        gameObject.SetActive(shopping);
        if (shopping)
            UpdateCurrencyText();
    }

    void UpdateCurrencyText()
    {
        if (!currencyText || gameState == null)
            return;

        currencyText.text = $"Cigarettes amount: {gameState.currentCurrency.Value}";
    }

    void EnsureCurrencyText()
    {
        if (currencyText)
            return;

        var existing = transform.Find("currencyTextShopping");
        if (existing)
        {
            currencyText = existing.GetComponent<TMP_Text>();
            if (currencyText)
                return;
        }

        var go = new GameObject("currencyTextShopping", typeof(RectTransform), typeof(TextMeshProUGUI));
        var rect = go.GetComponent<RectTransform>();
        rect.SetParent(transform, false);
        rect.anchorMin = new Vector2(1f, 1f);
        rect.anchorMax = new Vector2(1f, 1f);
        rect.pivot = new Vector2(1f, 1f);
        rect.anchoredPosition = new Vector2(-40f, -40f);
        rect.sizeDelta = new Vector2(360f, 56f);

        var tmp = go.GetComponent<TextMeshProUGUI>();
        tmp.alignment = TextAlignmentOptions.Right;
        tmp.fontSize = 30f;
        tmp.color = Color.white;
        tmp.text = string.Empty;

        currencyText = tmp;
    }
}
