using UnityEngine;

public enum GameplayItemCategory
{
    None,
    Pill,
    Consumable,
    DieUpgrade,
    TableRule
}

public enum GameplayItemRarity
{
    Common,
    Uncommon,
    Rare,
    Epic,
    Legendary
}

public enum GameplayItemEffect
{
    None,
    EmergencyIgnore,
    LuckyCigarette,
    Wire,
    QuickCount,
    HeavyCount,
    RagsToRiches,
    SixthSense,
    EvenOdds,
    OddEven,
    EvenOddsV2,
    OddEvenV2,
    CeilingFan,
    FloorJack,
    CoffeeThermos,
    IronDiceCup,
    Painkillers,
    LuckySeven,
    AllFourThat,
    TwoTowers,
    Yahtzee,
    MirrorEcho,
    SnakeCharmer,
    DiceTray,
    PocketSand,
    ExplodingSixes,
    DoomClock,
    DevilsDelight,
    Straight,
    Yoinker,
    Earbud,
    IronHand,
    SoftTouch,
    FunGame,
    ReverseGrabber,
    Grabber,
    CreditCard
}

/// <summary>Data-only definition for an item. Visuals remain in a referenced prefab.</summary>
[CreateAssetMenu(fileName = "ItemDefinition", menuName = "_Dice/Items/Item Definition")]
public sealed class GameplayItemDefinition : ScriptableObject
{
    [SerializeField] string itemId;
    [SerializeField] string displayName;
    [TextArea, SerializeField] string description;
    [SerializeField] GameplayItemCategory category = GameplayItemCategory.Pill;
    [SerializeField] GameplayItemRarity rarity = GameplayItemRarity.Common;
    [SerializeField] GameplayItemEffect effect;
    [Min(0), SerializeField] int basePrice = 1;
    [SerializeField] GameObject visualPrefab;

    public string ItemId => string.IsNullOrWhiteSpace(itemId) ? name : itemId;
    public string DisplayName => string.IsNullOrWhiteSpace(displayName) ? ItemId : displayName;
    public string Description => description;
    public GameplayItemCategory Category => category;
    public GameplayItemRarity Rarity => rarity;
    public GameplayItemEffect Effect => effect;
    public int BasePrice => Mathf.Max(0, basePrice);
    public GameObject VisualPrefab => visualPrefab;
}
