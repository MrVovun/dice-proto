using UnityEngine;
using TMPro;
using BlackboardSource;

/// <summary>
/// Shows current die under cursor and how many dice are selected.
/// </summary>
public class UIDiceSelectionStatus : MonoBehaviour
{
    [SerializeField] PlayerDiceSelectionSystem selection;
    [SerializeField] BB_GameState gameState;
    [SerializeField] BB_GameEvents gameEvents;
    [SerializeField] TMP_Text currentDieText;
    [SerializeField] TMP_Text selectedCountText;
    [SerializeField] TMP_Text phaseText;
    [SerializeField] TMP_Text scoreText;
    [SerializeField] TMP_Text rollResultText;
    [SerializeField] TMP_Text currencyText;
    bool gameEventsSubscribed;

    void Awake()
    {
        gameState = gameState.runtimeCopy as BB_GameState;
        if (gameEvents)
            gameEvents = gameEvents.runtimeCopy as BB_GameEvents;

        EnsureStatusTexts();

        if (gameState)
        {
            gameState.matchState.AddListenerAndUpdate(OnMatchStateChanged);
            gameState.playerRoundWins.AddListenerAndUpdate(_ => UpdateScoreText());
            gameState.opponentRoundWins.AddListenerAndUpdate(_ => UpdateScoreText());
            gameState.currentCurrency.AddListenerAndUpdate(_ => UpdateCurrencyText());
        }

        TryBindGameEvents();
    }

    void Start()
    {
        TryBindGameEvents();
    }

    void Update()
    {
        if (!selection)
            return;

        var die = selection.CurrentDie;
        if (currentDieText)
            currentDieText.text = die ? die.name : "No Die";
        if (selectedCountText)
            selectedCountText.text = $"Selected: {selection.SelectedCount}";
    }

    void OnMatchStateChanged(MatchState state)
    {
        bool declarationActive = state == MatchState.RoundDeclaration;
        if (currentDieText)
            currentDieText.gameObject.SetActive(declarationActive);
        if (selectedCountText)
            selectedCountText.gameObject.SetActive(declarationActive);

        if (phaseText == null)
            return;

        switch (state)
        {
            case MatchState.RoundDeclaration:
                phaseText.text = $"Round {gameState.currentRound.Value} - Declare dice";
                break;
            case MatchState.RoundDiceRoll:
                phaseText.text = "Rolling...";
                break;
            case MatchState.MatchEnded:
                phaseText.text = gameState.lastMatchResult.Value == Result.Win
                    ? "Match winner: Player"
                    : "Match winner: Opponent";
                break;
        }
    }

    void OnRoundStart(int round)
    {
        if (phaseText)
            phaseText.text = $"Round {round} Start";
    }

    void OnRollResult(BB_GameEvents.RoundResult result)
    {
        if (result == null || rollResultText == null)
            return;

        bool tie = (result.playerBust && result.opponentBust) || result.playerTotal == result.opponentTotal;
        bool playerWinsRound = false;
        if (!tie)
        {
            if (result.playerBust)
                playerWinsRound = false;
            else if (result.opponentBust)
                playerWinsRound = true;
            else
                playerWinsRound = result.playerTotal > result.opponentTotal;
        }

        string playerLine = result.playerBust
            ? $"Player: Bust ({result.playerDiceCount} dice)"
            : $"Player: {result.playerTotal} ({result.playerDiceCount} dice)";

        string opponentLine = result.opponentBust
            ? $"Opponent: Bust ({result.opponentDiceCount} dice)"
            : $"Opponent: {result.opponentTotal} ({result.opponentDiceCount} dice)";

        string winnerLine = tie
            ? "Round winner: Tie"
            : playerWinsRound ? "Round winner: Player" : "Round winner: Opponent";

        rollResultText.text = $"{playerLine} | {opponentLine}\n{winnerLine}";
    }

    void UpdateScoreText()
    {
        if (scoreText == null || gameState == null)
            return;

        scoreText.text = $"Score {gameState.playerRoundWins.Value} - {gameState.opponentRoundWins.Value}";
    }

    void UpdateCurrencyText()
    {
        if (currencyText == null || gameState == null)
            return;

        currencyText.text = $"Cigarettes amount: {gameState.currentCurrency.Value}";
    }

    void EnsureStatusTexts()
    {
        if (!phaseText)
            phaseText = FindOrCreateText("phaseText", new Vector2(0f, -210f), new Vector2(900f, 50f));
        if (!scoreText)
            scoreText = FindOrCreateText("scoreText", new Vector2(0f, -240f), new Vector2(600f, 50f));
        if (!rollResultText)
            rollResultText = FindOrCreateText("rollResultText", new Vector2(0f, -286f), new Vector2(900f, 120f));
        if (!currencyText)
            currencyText = FindOrCreateText("currencyText", new Vector2(420f, 310f), new Vector2(320f, 50f));

        if (phaseText)
            phaseText.text = string.Empty;
        if (scoreText)
            scoreText.text = string.Empty;
        if (rollResultText)
            rollResultText.text = string.Empty;
        if (currencyText)
        {
            currencyText.alignment = TextAlignmentOptions.Right;
            currencyText.text = string.Empty;
        }
    }

    void TryBindGameEvents()
    {
        if (gameEventsSubscribed)
            return;

        if (!gameEvents && BlackboardManager.Instance != null)
            gameEvents = BlackboardManager.Instance.GetBlackboard(DiceBlackboards.GameEvents) as BB_GameEvents;

        if (!gameEvents)
            return;

        gameEvents.rollResult.AddListener(OnRollResult);
        gameEvents.roundStart.AddListener(OnRoundStart);
        gameEventsSubscribed = true;
    }

    TMP_Text FindOrCreateText(string objectName, Vector2 anchoredPosition, Vector2 size)
    {
        var existing = transform.Find(objectName);
        if (existing)
        {
            var existingTmp = existing.GetComponent<TMP_Text>();
            if (existingTmp)
                return existingTmp;
        }

        var go = new GameObject(objectName, typeof(RectTransform), typeof(TextMeshProUGUI));
        var rect = go.GetComponent<RectTransform>();
        rect.SetParent(transform, false);
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = anchoredPosition;
        rect.sizeDelta = size;
        rect.pivot = new Vector2(0.5f, 0.5f);

        var tmp = go.GetComponent<TextMeshProUGUI>();
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.fontSize = currentDieText ? currentDieText.fontSize : 24f;
        tmp.color = currentDieText ? currentDieText.color : Color.white;
        if (currentDieText != null)
            tmp.font = currentDieText.font;

        return tmp;
    }
}
