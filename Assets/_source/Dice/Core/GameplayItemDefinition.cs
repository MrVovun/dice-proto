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

public enum DieUpgradeType
{
    None,
    Brushed,
    Weighted,
    Safe,
    Golden,
    Glass,
    Investment,
    Risky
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

    [Header("Die Upgrade")]
    [Tooltip("Used only when Category is Die Upgrade.")]
    [SerializeField] DieUpgradeType dieUpgradeType;
    [Tooltip("Safe: fixed face. Glass: score bonus. Other upgrades may use their documented default when this is zero.")]
    [SerializeField] int upgradeValue;
    [Tooltip("Weighted: chance to reroll a 1 into a value above 1.")]
    [Range(0f, 1f), SerializeField] float upgradeChance = 0.5f;
    [Tooltip("Golden: number of randomly selected golden faces.")]
    [Min(0), SerializeField] int affectedSideCount = 3;
    [Tooltip("Optional full material replacement for an upgraded die. Leave empty to preserve the die's existing face texture and use the tint below.")]
    [SerializeField] Material upgradeMaterial;
    [Tooltip("Optional color multiplied over the die's existing material. Clear uses the built-in color for this upgrade type.")]
    [ColorUsage(true, true), SerializeField] Color upgradeTint = Color.clear;
    [Tooltip("Strength of the texture-preserving tint overlay when no Upgrade Material is assigned. 1 is strongest; lower values keep more of the original die appearance.")]
    [Range(0.05f, 1f), SerializeField] float upgradeOpacity = 1f;

    [Header("Consumable")]
    [Tooltip("Primary configurable amount. Used for dice-count changes and Credit Card's immediate currency gain. Zero uses the documented default.")]
    [SerializeField] int consumableValue;
    [Tooltip("Secondary configurable amount. Credit Card uses this as the next-shop price increase. Zero uses the documented default.")]
    [SerializeField] int consumableSecondaryValue;

    public string ItemId => string.IsNullOrWhiteSpace(itemId) ? name : itemId;
    public string DisplayName => string.IsNullOrWhiteSpace(displayName) ? ItemId : displayName;
    public string Description => description;
    public GameplayItemCategory Category => category;
    public GameplayItemRarity Rarity => rarity;
    public GameplayItemEffect Effect => effect;
    public int BasePrice => Mathf.Max(0, basePrice);
    public GameObject VisualPrefab => visualPrefab;
    public DieUpgradeType DieUpgradeType => dieUpgradeType;
    public int UpgradeValue => upgradeValue;
    public float UpgradeChance => Mathf.Clamp01(upgradeChance);
    public int AffectedSideCount => Mathf.Max(0, affectedSideCount);
    public Material UpgradeMaterial => upgradeMaterial;
    public int ConsumableValue => consumableValue;
    public int ConsumableSecondaryValue => consumableSecondaryValue;
    public Color UpgradeTint
    {
        get
        {
            Color tint = upgradeTint != Color.clear ? upgradeTint : GetDefaultUpgradeTint(dieUpgradeType);
            tint.a = Mathf.Clamp(upgradeOpacity, 0.05f, 1f);
            return tint;
        }
    }

    static Color GetDefaultUpgradeTint(DieUpgradeType upgradeType)
    {
        switch (upgradeType)
        {
            case DieUpgradeType.Brushed: return new Color(0.35f, 0.9f, 1f, 1f);
            case DieUpgradeType.Weighted: return new Color(0.68f, 0.42f, 1f, 1f);
            case DieUpgradeType.Safe: return new Color(0.35f, 1f, 0.48f, 1f);
            case DieUpgradeType.Golden: return new Color(1f, 0.64f, 0.08f, 1f);
            case DieUpgradeType.Glass: return new Color(0.65f, 0.9f, 1.15f, 1f);
            case DieUpgradeType.Investment: return new Color(0.15f, 0.85f, 0.68f, 1f);
            case DieUpgradeType.Risky: return new Color(1f, 0.18f, 0.2f, 1f);
            default: return Color.white;
        }
    }
}

/// <summary>Persistent upgrade data attached to one logical player die.</summary>
public sealed class DieUpgradeState : MonoBehaviour
{
    const string TintOverlayName = "UpgradeTintOverlay";
    const string DiceOverlayLayerName = "dice-outline";

    [SerializeField] GameplayItemDefinition definition;
    [SerializeField] DieUpgradeType type;
    [SerializeField] int value;
    [SerializeField] float chance;
    [SerializeField] System.Collections.Generic.List<int> affectedSides = new System.Collections.Generic.List<int>();

    public GameplayItemDefinition Definition => definition;
    public DieUpgradeType Type => type;
    public bool IsUpgraded => type != DieUpgradeType.None;
    public string DisplayName => definition ? definition.DisplayName : type.ToString();
    public System.Collections.Generic.IReadOnlyList<int> AffectedSides => affectedSides;

    public bool TryApply(GameplayItemDefinition upgrade, int sideCount)
    {
        if (IsUpgraded || !upgrade || upgrade.Category != GameplayItemCategory.DieUpgrade ||
            upgrade.DieUpgradeType == DieUpgradeType.None || sideCount < 1)
            return false;

        definition = upgrade;
        type = upgrade.DieUpgradeType;
        value = upgrade.UpgradeValue;
        chance = upgrade.UpgradeChance;
        affectedSides.Clear();

        switch (type)
        {
            case DieUpgradeType.Brushed:
                AddRandomUniqueSides(sideCount, 1);
                break;
            case DieUpgradeType.Golden:
                AddRandomUniqueSides(sideCount, Mathf.Min(sideCount, Mathf.Max(1, upgrade.AffectedSideCount)));
                break;
        }

        ApplyVisuals();
        return true;
    }

    public void CopyFrom(DieUpgradeState source)
    {
        if (!source)
            return;

        definition = source.definition;
        type = source.type;
        value = source.value;
        chance = source.chance;
        affectedSides = source.affectedSides != null
            ? new System.Collections.Generic.List<int>(source.affectedSides)
            : new System.Collections.Generic.List<int>();
        ApplyVisuals();
    }

    /// <summary>
    /// Applies an optional replacement material or a non-destructive tint while
    /// preserving each die type's original face texture.
    /// </summary>
    public void ApplyVisuals()
    {
        if (!definition || type == DieUpgradeType.None)
            return;

        Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
        Material replacement = definition.UpgradeMaterial;
        Color tint = definition.UpgradeTint;

        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer target = renderers[i];
            if (!target || target is ParticleSystemRenderer ||
                target.gameObject.name.IndexOf("outline", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                target.gameObject.name.Equals(TintOverlayName, System.StringComparison.Ordinal))
                continue;

            if (replacement)
            {
                Material[] materials = target.sharedMaterials;
                for (int materialIndex = 0; materialIndex < materials.Length; materialIndex++)
                    materials[materialIndex] = replacement;
                target.sharedMaterials = materials;
                continue;
            }

            ApplyTintOverlay(target, tint);
        }
    }

    static void ApplyTintOverlay(Renderer sourceRenderer, Color tint)
    {
        MeshFilter sourceFilter = sourceRenderer.GetComponent<MeshFilter>();
        if (!sourceFilter || !sourceFilter.sharedMesh)
            return;

        Transform existing = sourceRenderer.transform.Find(TintOverlayName);
        GameObject overlayObject;
        if (existing)
        {
            overlayObject = existing.gameObject;
        }
        else
        {
            overlayObject = new GameObject(TintOverlayName);
            overlayObject.transform.SetParent(sourceRenderer.transform, false);
            overlayObject.transform.localPosition = Vector3.zero;
            overlayObject.transform.localRotation = Quaternion.identity;
            overlayObject.transform.localScale = Vector3.one * 1.002f;
            overlayObject.AddComponent<MeshFilter>().sharedMesh = sourceFilter.sharedMesh;
        }

        int overlayLayer = LayerMask.NameToLayer(DiceOverlayLayerName);
        overlayObject.layer = overlayLayer >= 0 ? overlayLayer : sourceRenderer.gameObject.layer;
        MeshRenderer overlayRenderer = overlayObject.GetComponent<MeshRenderer>();
        if (!overlayRenderer)
            overlayRenderer = overlayObject.AddComponent<MeshRenderer>();

        Shader tintShader = Shader.Find("Dice/Upgrade Tint");
        if (!tintShader)
        {
            Debug.LogWarning("DieUpgradeState: Dice/Upgrade Tint shader was not found.", sourceRenderer);
            return;
        }

        Material tintMaterial = new Material(tintShader)
        {
            name = $"{sourceRenderer.name} Upgrade Tint",
            hideFlags = HideFlags.DontSave
        };
        Material sourceMaterial = sourceRenderer.sharedMaterial;
        if (sourceMaterial && sourceMaterial.HasProperty("_MainTex"))
        {
            tintMaterial.SetTexture("_MainTex", sourceMaterial.GetTexture("_MainTex"));
            tintMaterial.SetTextureScale("_MainTex", sourceMaterial.GetTextureScale("_MainTex"));
            tintMaterial.SetTextureOffset("_MainTex", sourceMaterial.GetTextureOffset("_MainTex"));
        }
        tintMaterial.SetColor("_Color", tint);

        overlayRenderer.sharedMaterial = tintMaterial;
        overlayRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        overlayRenderer.receiveShadows = false;
        overlayRenderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
        overlayRenderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
    }

    public int ResolveFace(int rolledFace, int sideCount)
    {
        sideCount = Mathf.Max(1, sideCount);
        rolledFace = Mathf.Clamp(rolledFace, 1, sideCount);

        switch (type)
        {
            case DieUpgradeType.Brushed:
                return affectedSides.Contains(rolledFace)
                    ? RandomFaceExcluding(sideCount, rolledFace)
                    : rolledFace;
            case DieUpgradeType.Weighted:
                return rolledFace == 1 && sideCount > 1 && Random.value < chance
                    ? Random.Range(2, sideCount + 1)
                    : rolledFace;
            case DieUpgradeType.Safe:
                return Mathf.Clamp(value > 0 ? value : 3, 1, sideCount);
            case DieUpgradeType.Risky:
                return sideCount == 1 || Random.value < 0.5f ? 1 : sideCount;
            default:
                return rolledFace;
        }
    }

    public int GetScoreBonus(int resolvedFace, int roundNumber)
    {
        switch (type)
        {
            case DieUpgradeType.Glass:
                return value != 0 ? value : 2;
            case DieUpgradeType.Investment:
                if (roundNumber == 3)
                    return resolvedFace;
                return roundNumber == 1 || roundNumber == 2 ? -1 : 0;
            default:
                return 0;
        }
    }

    public int GetWinCurrencyBonus(int resolvedFace)
    {
        return type == DieUpgradeType.Golden && affectedSides.Contains(resolvedFace) ? 1 : 0;
    }

    void AddRandomUniqueSides(int sideCount, int count)
    {
        var candidates = new System.Collections.Generic.List<int>(sideCount);
        for (int i = 1; i <= sideCount; i++)
            candidates.Add(i);

        for (int i = candidates.Count - 1; i > 0; i--)
        {
            int swapIndex = Random.Range(0, i + 1);
            (candidates[i], candidates[swapIndex]) = (candidates[swapIndex], candidates[i]);
        }

        for (int i = 0; i < count && i < candidates.Count; i++)
            affectedSides.Add(candidates[i]);
    }

    static int RandomFaceExcluding(int sideCount, int excluded)
    {
        if (sideCount <= 1)
            return 1;

        int rolled = Random.Range(1, sideCount);
        return rolled >= excluded ? rolled + 1 : rolled;
    }
}
