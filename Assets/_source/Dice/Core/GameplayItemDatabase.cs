using System.Collections.Generic;
using UnityEngine;

/// <summary>Central catalog used to resolve stable item IDs into item definitions.</summary>
[CreateAssetMenu(fileName = "ItemDatabase", menuName = "_Dice/Items/Item Database")]
public sealed class GameplayItemDatabase : ScriptableObject
{
    [SerializeField] List<GameplayItemDefinition> items = new List<GameplayItemDefinition>();

    public IReadOnlyList<GameplayItemDefinition> Items => items;

    public GameplayItemDefinition GetById(string itemId)
    {
        if (string.IsNullOrWhiteSpace(itemId))
            return null;

        if (items == null)
            return null;

        for (int i = 0; i < items.Count; i++)
        {
            var item = items[i];
            if (item && item.ItemId == itemId)
                return item;
        }

        return null;
    }

    public bool TryGetById(string itemId, out GameplayItemDefinition definition)
    {
        definition = GetById(itemId);
        return definition;
    }
}
