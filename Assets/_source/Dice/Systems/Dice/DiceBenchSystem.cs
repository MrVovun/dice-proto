using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Manages the player's bench of dice on the table, spawning defaults into anchor positions.
/// </summary>
public class DiceBenchSystem : MonoBehaviour
{
    [SerializeField] Transform[] diceAnchors;
    [SerializeField] List<GameObject> defaultDicePrefabs = new List<GameObject>();
    [SerializeField] int defaultDiceCount = 3;

    readonly List<BaseDie> runtimeDice = new List<BaseDie>();
    public IReadOnlyList<BaseDie> RuntimeDice => runtimeDice;

    void Awake()
    {
        SpawnDefaults();
    }

    public void SpawnDefaults()
    {
        ClearRuntimeDice();

        if (diceAnchors == null || diceAnchors.Length == 0)
            return;

        if (defaultDicePrefabs == null || defaultDicePrefabs.Count == 0)
            return;

        int count = Mathf.Min(defaultDiceCount, diceAnchors.Length);
        for (int i = 0; i < count; i++)
        {
            var prefab = defaultDicePrefabs[Mathf.Clamp(i, 0, defaultDicePrefabs.Count - 1)];
            if (!prefab)
                continue;

            var anchor = diceAnchors[i];
            var go = GameObject.Instantiate(prefab, anchor.position, anchor.rotation);
            go.transform.SetParent(anchor, true);
            var s = anchor.lossyScale;
            go.transform.localScale = new Vector3(
                s.x != 0f ? 1f / s.x : 1f,
                s.y != 0f ? 1f / s.y : 1f,
                s.z != 0f ? 1f / s.z : 1f
            );
            var die = go.GetComponent<BaseDie>();
            var sourceDie = prefab.GetComponent<Die>();
            if (sourceDie != null)
            {
                var spawnSource = go.GetComponent<DieSpawnSource>();
                if (spawnSource == null)
                    spawnSource = go.AddComponent<DieSpawnSource>();
                spawnSource.sourcePrefab = sourceDie;
            }
            if (die)
                runtimeDice.Add(die);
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
    }
}
