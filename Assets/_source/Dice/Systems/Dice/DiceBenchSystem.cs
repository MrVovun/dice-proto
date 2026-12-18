using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Manages the player's visible roster and the opponent's separate logical roster.
/// Opponent dice are instantiated by DiceRollSystem only when the opponent throws.
/// </summary>
public class DiceBenchSystem : MonoBehaviour
{
    [SerializeField] Transform[] diceAnchors;
    [SerializeField] List<GameObject> defaultDicePrefabs = new List<GameObject>();
    [SerializeField] int defaultDiceCount = 3;
    [Tooltip("Maximum pool size when progression or table rules add dice. Zero uses GameRules.maxDicesInPlayerHand.")]
    [SerializeField] int maximumRuntimeDice;
    [Tooltip("Optional local spacing for generated overflow anchors. Zero infers spacing from the last two anchors.")]
    [SerializeField] Vector3 overflowAnchorLocalOffset;

    readonly List<BaseDie> runtimeDice = new List<BaseDie>();
    readonly List<BaseDie> opponentRuntimeDice = new List<BaseDie>();
    readonly List<Transform> runtimeAnchors = new List<Transform>();
    BB_GameEvents gameEvents;
    BB_GameRules gameRules;
    BB_GameAssets gameAssets;
    bool subscribed;
    public IReadOnlyList<BaseDie> RuntimeDice => runtimeDice;
    public IReadOnlyList<BaseDie> OpponentRuntimeDice => opponentRuntimeDice;

    void Awake()
    {
        InitializeRuntimeAnchors();
        SpawnDefaults();
        TrySubscribe();
    }

    void Start()
    {
        TrySubscribe();
    }

    void Update()
    {
        if (!subscribed)
            TrySubscribe();
    }

    public void SpawnDefaults()
    {
        ClearRuntimeDice();

        if (runtimeAnchors.Count == 0)
            return;

        if (defaultDicePrefabs == null || defaultDicePrefabs.Count == 0)
            return;

        int count = Mathf.Min(defaultDiceCount, runtimeAnchors.Count);
        for (int i = 0; i < count; i++)
        {
            var prefab = defaultDicePrefabs[Mathf.Clamp(i, 0, defaultDicePrefabs.Count - 1)];
            if (!prefab)
                continue;

            if (SpawnDie(prefab, runtimeAnchors[i]))
                AddOpponentDice(prefab, 1);
        }
    }

    public void ClearRuntimeDice()
    {
        for (int i = 0; i < runtimeDice.Count; i++)
        {
            if (runtimeDice[i])
                GameObject.Destroy(runtimeDice[i].gameObject);
        }
        runtimeDice.Clear();
        opponentRuntimeDice.Clear();
    }

    /// <summary>Adds independent roster entries to both sides.</summary>
    public int AddDice(GameObject prefab, int count)
    {
        if (!prefab || count <= 0)
            return 0;

        int playerAdded = AddPlayerDice(prefab, count);
        AddOpponentDice(prefab, count);
        return playerAdded;
    }

    int AddPlayerDice(GameObject prefab, int count)
    {
        int maximum = GetMaximumRuntimeDice();
        count = Mathf.Min(count, Mathf.Max(0, maximum - runtimeDice.Count));
        int added = 0;
        for (int i = 0; i < runtimeAnchors.Count && added < count; i++)
        {
            Transform anchor = runtimeAnchors[i];
            if (!anchor || IsAnchorOccupied(anchor))
                continue;

            if (SpawnDie(prefab, anchor))
                added++;
        }

        while (added < count)
        {
            Transform anchor = CreateOverflowAnchor();
            if (!anchor || !SpawnDie(prefab, anchor))
                break;
            added++;
        }

        return added;
    }

    int AddOpponentDice(GameObject prefab, int count)
    {
        BaseDie die = prefab ? prefab.GetComponent<BaseDie>() : null;
        if (!die || count <= 0)
            return 0;

        int maximum = GetMaximumRuntimeDice();
        int added = Mathf.Min(count, Mathf.Max(0, maximum - opponentRuntimeDice.Count));
        for (int i = 0; i < added; i++)
            opponentRuntimeDice.Add(die);
        return added;
    }

    /// <summary>Removes matching dice independently from both sides.</summary>
    public int RemoveDice(DieSides sides, int count, int minimumTotalDice = 1)
    {
        int playerRemoved = RemovePlayerDice(sides, count, minimumTotalDice);
        RemoveOpponentDice(sides, count, minimumTotalDice);
        return playerRemoved;
    }

    int RemovePlayerDice(DieSides sides, int count, int minimumTotalDice)
    {
        int removable = Mathf.Max(0, runtimeDice.Count - Mathf.Max(1, minimumTotalDice));
        int target = Mathf.Min(Mathf.Max(0, count), removable);
        int removed = 0;

        // The anchors are authored from left to right. Always remove the matching
        // die on the highest anchor first so the table-rule result is predictable.
        while (removed < target)
        {
            int candidateIndex = -1;
            int rightmostAnchorIndex = -1;
            for (int i = 0; i < runtimeDice.Count; i++)
            {
                Die die = runtimeDice[i] as Die;
                if (!die || die.Sides != sides)
                    continue;

                int anchorIndex = runtimeAnchors.IndexOf(die.transform.parent);
                if (anchorIndex >= rightmostAnchorIndex)
                {
                    rightmostAnchorIndex = anchorIndex;
                    candidateIndex = i;
                }
            }

            if (candidateIndex < 0)
                break;

            Die dieToRemove = runtimeDice[candidateIndex] as Die;
            runtimeDice.RemoveAt(candidateIndex);
            if (dieToRemove)
                Destroy(dieToRemove.gameObject);
            removed++;
        }

        return removed;
    }

    int RemoveOpponentDice(DieSides sides, int count, int minimumTotalDice)
    {
        int removable = Mathf.Max(0, opponentRuntimeDice.Count - Mathf.Max(1, minimumTotalDice));
        int target = Mathf.Min(Mathf.Max(0, count), removable);
        int removed = 0;

        for (int i = opponentRuntimeDice.Count - 1; i >= 0 && removed < target; i--)
        {
            Die die = opponentRuntimeDice[i] as Die;
            if (!die || die.Sides != sides)
                continue;

            opponentRuntimeDice.RemoveAt(i);
            removed++;
        }

        return removed;
    }

    BaseDie SpawnDie(GameObject prefab, Transform anchor)
    {
        if (!prefab || !anchor)
            return null;

        GameObject go = Instantiate(prefab, anchor.position, anchor.rotation);
        go.transform.SetParent(anchor, true);
        Vector3 scale = anchor.lossyScale;
        go.transform.localScale = new Vector3(
            scale.x != 0f ? 1f / scale.x : 1f,
            scale.y != 0f ? 1f / scale.y : 1f,
            scale.z != 0f ? 1f / scale.z : 1f);

        BaseDie die = go.GetComponent<BaseDie>();
        Die sourceDie = prefab.GetComponent<Die>();
        if (sourceDie != null)
        {
            DieSpawnSource spawnSource = go.GetComponent<DieSpawnSource>();
            if (spawnSource == null)
                spawnSource = go.AddComponent<DieSpawnSource>();
            spawnSource.sourcePrefab = sourceDie;
        }

        if (die)
            runtimeDice.Add(die);
        return die;
    }

    bool IsAnchorOccupied(Transform anchor)
    {
        for (int i = 0; i < runtimeDice.Count; i++)
        {
            BaseDie die = runtimeDice[i];
            if (die && die.transform.parent == anchor)
                return true;
        }

        return false;
    }

    void InitializeRuntimeAnchors()
    {
        runtimeAnchors.Clear();
        if (diceAnchors == null)
            return;

        for (int i = 0; i < diceAnchors.Length; i++)
        {
            if (diceAnchors[i])
                runtimeAnchors.Add(diceAnchors[i]);
        }
    }

    Transform CreateOverflowAnchor()
    {
        Transform last = runtimeAnchors.Count > 0 ? runtimeAnchors[runtimeAnchors.Count - 1] : null;
        Transform parent = last && last.parent ? last.parent : transform;
        Vector3 offset = overflowAnchorLocalOffset;
        if (offset.sqrMagnitude < 0.000001f && runtimeAnchors.Count >= 2)
        {
            Transform previous = runtimeAnchors[runtimeAnchors.Count - 2];
            offset = last.localPosition - previous.localPosition;
        }
        if (offset.sqrMagnitude < 0.000001f)
            offset = new Vector3(0.18f, 0f, 0f);

        var anchorObject = new GameObject($"DiceAnchor_Runtime_{runtimeAnchors.Count + 1}");
        Transform anchor = anchorObject.transform;
        anchor.SetParent(parent, false);
        anchor.localPosition = last ? last.localPosition + offset : offset * runtimeAnchors.Count;
        anchor.localRotation = last ? last.localRotation : Quaternion.identity;
        anchor.localScale = last ? last.localScale : Vector3.one;
        runtimeAnchors.Add(anchor);
        return anchor;
    }

    int GetMaximumRuntimeDice()
    {
        if (maximumRuntimeDice > 0)
            return maximumRuntimeDice;
        if (gameRules != null && gameRules.maxDicesInPlayerHand.Value > 0)
            return gameRules.maxDicesInPlayerHand.Value;
        return 10;
    }

    void TrySubscribe()
    {
        if (subscribed || BlackboardSource.BlackboardManager.Instance == null)
            return;

        gameEvents = BlackboardSource.BlackboardManager.Instance.GetBlackboard(DiceBlackboards.GameEvents) as BB_GameEvents;
        gameRules = BlackboardSource.BlackboardManager.Instance.GetBlackboard(DiceBlackboards.GameRules) as BB_GameRules;
        gameAssets = BlackboardSource.BlackboardManager.Instance.GetBlackboard(DiceBlackboards.GameAssets) as BB_GameAssets;
        if (gameEvents == null)
            return;

        gameEvents.tableRuleSelected.AddListener(OnTableRuleSelected);
        gameEvents.opponentDefeatProgression.AddListener(OnOpponentDefeatProgression);
        gameEvents.runStarted.AddListener(SpawnDefaults);
        subscribed = true;
    }

    void OnOpponentDefeatProgression()
    {
        if (gameRules == null || !gameRules.opponentDefeatDiceProgressionEnabled.Value)
            return;

        int count = Mathf.Max(0, gameRules.opponentDefeatDiceCount.Value);
        if (count == 0)
            return;

        DieSides sides = gameRules.opponentDefeatDieSides.Value;
        if (gameAssets == null)
        {
            Debug.LogWarning(
                "DiceBenchSystem: cannot add opponent-defeat dice because the GameAssets blackboard is not registered at runtime.",
                this);
            return;
        }

        GameObject prefab = GetDiePrefab(sides);
        if (!prefab)
        {
            Debug.LogWarning(
                $"DiceBenchSystem: cannot add opponent-defeat {sides}; no matching prefab is assigned in GameAssets.",
                this);
            return;
        }

        int playerBefore = runtimeDice.Count;
        int opponentBefore = opponentRuntimeDice.Count;
        AddDice(prefab, count);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        Debug.Log(
            $"Opponent-defeat dice progression: +{runtimeDice.Count - playerBefore} {sides} to player, " +
            $"+{opponentRuntimeDice.Count - opponentBefore} {sides} to opponent; " +
            $"player roster={runtimeDice.Count}, opponent roster={opponentRuntimeDice.Count}.",
            this);
#endif
    }

    void OnTableRuleSelected(TableRuleId id)
    {
        TableRuleDefinition definition = TableRuleRules.GetDefinition(
            gameRules != null ? gameRules.tableRules.Value : null,
            id);
        if (definition == null)
            return;

        int count = Mathf.Max(1, definition.value);
        if (definition.effect == TableRuleEffect.AddDice)
            AddDice(GetDiePrefab(definition.dieSides), count);
        else if (definition.effect == TableRuleEffect.RemoveDice)
            RemoveDice(definition.dieSides, count, 1);
    }

    GameObject GetDiePrefab(DieSides sides)
    {
        if (gameAssets == null)
            return null;

        return sides switch
        {
            DieSides.D4 => gameAssets.dice_4,
            DieSides.D6 => gameAssets.dice_6,
            DieSides.D8 => gameAssets.dice_8,
            DieSides.D10 => gameAssets.dice_10,
            DieSides.D12 => gameAssets.dice_12,
            DieSides.D20 => gameAssets.dice_20,
            _ => null
        };
    }

    void OnDestroy()
    {
        if (!subscribed || gameEvents == null)
            return;

        gameEvents.tableRuleSelected.RemoveListener(OnTableRuleSelected);
        gameEvents.opponentDefeatProgression.RemoveListener(OnOpponentDefeatProgression);
        gameEvents.runStarted.RemoveListener(SpawnDefaults);
    }
}
