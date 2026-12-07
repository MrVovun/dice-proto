using System;
using System.Collections.Generic;
using BlackboardSource;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

/// <summary>
/// Scene-authored table-rule picker. Build and style the panel in the Canvas,
/// then assign its references here; this component only supplies data and actions.
/// </summary>
public sealed class UITableRuleSelection : MonoBehaviour
{
    [Serializable]
    public sealed class ChoiceView
    {
        [Tooltip("Optional root used to show/hide this choice when fewer cards are offered.")]
        public GameObject root;
        public TMP_Text numberText;
        public TMP_Text nameText;
        public TMP_Text descriptionText;
        [Tooltip("Optional label such as 'Already active'.")]
        public TMP_Text ownedText;
        public Button selectButton;
    }

    [Header("Data")]
    [SerializeField] BB_GameState gameState;
    [SerializeField] BB_GameRules gameRules;
    [SerializeField] BB_GameEvents gameEvents;

    [Header("Authored UI")]
    [Tooltip("The visual panel to show during selection. Keep the GameObject containing this script active at scene load.")]
    [SerializeField] GameObject panelRoot;
    [SerializeField] TMP_Text headingText;
    [SerializeField] TMP_Text feedbackText;
    [SerializeField] ChoiceView[] choices = new ChoiceView[3];

    [Header("Copy")]
    [SerializeField] string heading = "Choose a table rule";
    [SerializeField] string alreadyOwnedText = "Already active";

    readonly List<UnityAction> buttonActions = new List<UnityAction>();
    bool subscribed;

    void Awake()
    {
        ConfigureButtons();
        TryBind();
        Refresh();
    }

    void Start()
    {
        TryBind();
        Refresh();
    }

    void Update()
    {
        if (!subscribed)
            TryBind();
    }

    void TryBind()
    {
        if (subscribed)
            return;

        gameState = ResolveRuntime(gameState, DiceBlackboards.GameState);
        gameRules = ResolveRuntime(gameRules, DiceBlackboards.GameRules);
        gameEvents = ResolveRuntime(gameEvents, DiceBlackboards.GameEvents);
        if (!gameState || !gameRules || !gameEvents)
            return;

        gameState.matchState.AddListener(OnStateChanged);
        gameState.offeredTableRules.AddListener(OnOffersChanged);
        gameState.ownedTableRules.AddListener(OnOwnedRulesChanged);
        gameEvents.tableRuleSelectionRejected.AddListener(OnSelectionRejected);
        subscribed = true;
        Refresh();
    }

    T ResolveRuntime<T>(T assigned, string blackboardName) where T : Blackboard
    {
        if (BlackboardManager.Instance == null)
            return assigned && assigned.IsRuntime ? assigned : null;

        if (assigned)
        {
            T runtime = BlackboardManager.Instance.GetBlackboard(assigned) as T;
            if (runtime)
                return runtime;
        }

        return BlackboardManager.Instance.GetBlackboard(blackboardName) as T;
    }

    void ConfigureButtons()
    {
        buttonActions.Clear();
        if (choices == null)
            return;

        for (int i = 0; i < choices.Length; i++)
        {
            int capturedIndex = i;
            UnityAction action = () => SelectChoice(capturedIndex);
            buttonActions.Add(action);

            ChoiceView choice = choices[i];
            if (choice != null && choice.selectButton)
                choice.selectButton.onClick.AddListener(action);
        }
    }

    /// <summary>Zero-based choice index. Can also be called from a custom UI event.</summary>
    public void SelectChoice(int index)
    {
        if (!subscribed || gameState.matchState.Value != MatchState.TableRuleSelection)
            return;

        List<TableRuleId> offer = gameState.offeredTableRules.Value;
        if (offer == null || index < 0 || index >= offer.Count)
            return;

        using (gameEvents.Scope(this))
            gameEvents.tableRuleSelectionRequest.Invoke(offer[index], this);
    }

    void OnStateChanged(MatchState _) => Refresh();
    void OnOffersChanged(List<TableRuleId> _) => Refresh();
    void OnOwnedRulesChanged(List<TableRuleId> _) => Refresh();

    void OnSelectionRejected(string reason)
    {
        if (feedbackText)
            feedbackText.text = reason ?? string.Empty;
    }

    void Refresh()
    {
        bool visible = subscribed && gameState.matchState.Value == MatchState.TableRuleSelection;
        if (panelRoot)
            panelRoot.SetActive(visible);
        if (!visible)
            return;

        if (headingText)
            headingText.text = heading;
        if (feedbackText)
            feedbackText.text = string.Empty;

        List<TableRuleId> offer = gameState.offeredTableRules.Value;
        List<TableRuleId> owned = gameState.ownedTableRules.Value;
        for (int i = 0; choices != null && i < choices.Length; i++)
        {
            ChoiceView view = choices[i];
            if (view == null)
                continue;

            bool hasChoice = offer != null && i < offer.Count;
            if (view.root)
                view.root.SetActive(hasChoice);
            if (!hasChoice)
                continue;

            TableRuleId id = offer[i];
            TableRuleDefinition definition = TableRuleRules.GetDefinition(gameRules.tableRules.Value, id);
            bool isOwned = TableRuleRules.IsOwned(owned, id);

            if (view.numberText)
                view.numberText.text = (i + 1).ToString();
            if (view.nameText)
                view.nameText.text = definition != null ? definition.DisplayName : id.ToString();
            if (view.descriptionText)
                view.descriptionText.text = definition != null ? definition.description : string.Empty;
            if (view.ownedText)
            {
                view.ownedText.text = isOwned ? alreadyOwnedText : string.Empty;
                view.ownedText.gameObject.SetActive(isOwned);
            }
            if (view.selectButton)
                view.selectButton.interactable = !isOwned;
        }
    }

    void OnDestroy()
    {
        if (choices != null)
        {
            for (int i = 0; i < choices.Length && i < buttonActions.Count; i++)
            {
                ChoiceView choice = choices[i];
                if (choice != null && choice.selectButton)
                    choice.selectButton.onClick.RemoveListener(buttonActions[i]);
            }
        }

        if (!subscribed)
            return;

        gameState.matchState.RemoveListener(OnStateChanged);
        gameState.offeredTableRules.RemoveListener(OnOffersChanged);
        gameState.ownedTableRules.RemoveListener(OnOwnedRulesChanged);
        gameEvents.tableRuleSelectionRejected.RemoveListener(OnSelectionRejected);
    }
}
