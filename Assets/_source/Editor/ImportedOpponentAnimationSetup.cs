using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>
/// Builds the small runtime controllers used by AnimationSystem from the
/// animation-only Mixamo FBXs in Assets/_Assets/Animation.
/// </summary>
[InitializeOnLoad]
public static class ImportedOpponentAnimationSetup
{
    const string OutputRoot = "Assets/Resources/OpponentAnimation";

    static readonly ControllerDefinition[] Definitions =
    {
        new ControllerDefinition(
            "Whisperer",
            "Assets/_Assets/Animation/SittingWhisperer.fbx",
            "Assets/_Assets/Animation/Throwing Dice.fbx"),
        new ControllerDefinition(
            "Jester",
            "Assets/_Assets/Animation/SittingJester.fbx",
            "Assets/_Assets/Animation/Throwing Dice (1).fbx"),
        new ControllerDefinition(
            "Employee",
            "Assets/_Assets/Animation/SittingEmployee.fbx",
            "Assets/_Assets/Animation/Throwing Dice (2).fbx")
    };

    static ImportedOpponentAnimationSetup()
    {
        EditorApplication.delayCall += EnsureControllersExist;
    }

    [MenuItem("Tools/Psycho Dice/Rebuild Imported Opponent Animations")]
    public static void RebuildControllers()
    {
        EnsureOutputFolders();
        for (int i = 0; i < Definitions.Length; i++)
            BuildController(Definitions[i], true);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("Rebuilt imported opponent animation controllers.");
    }

    static void EnsureControllersExist()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            return;

        EnsureOutputFolders();
        bool createdAny = false;
        for (int i = 0; i < Definitions.Length; i++)
            createdAny |= BuildController(Definitions[i], false);

        if (!createdAny)
            return;

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("Created imported opponent animation controllers.");
    }

    static bool BuildController(ControllerDefinition definition, bool rebuild)
    {
        string controllerPath = $"{OutputRoot}/{definition.name}.controller";
        var existing = AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath);
        if (existing != null && !rebuild)
            return false;

        var idle = LoadClip(definition.idlePath);
        var throwClip = LoadClip(definition.throwPath);
        if (idle == null || throwClip == null)
        {
            Debug.LogError(
                $"Cannot build {definition.name} animation controller. " +
                $"Idle='{definition.idlePath}', Throw='{definition.throwPath}'.");
            return false;
        }

        if (existing != null)
            AssetDatabase.DeleteAsset(controllerPath);

        var controller = AnimatorController.CreateAnimatorControllerAtPath(controllerPath);
        var stateMachine = controller.layers[0].stateMachine;

        var idleState = stateMachine.AddState("Idle");
        idleState.motion = idle;
        idleState.writeDefaultValues = true;
        stateMachine.defaultState = idleState;

        var throwState = stateMachine.AddState("Throw");
        throwState.motion = throwClip;
        throwState.writeDefaultValues = true;

        var returnToIdle = throwState.AddTransition(idleState);
        returnToIdle.hasExitTime = true;
        returnToIdle.exitTime = 0.95f;
        returnToIdle.hasFixedDuration = true;
        returnToIdle.duration = 0.12f;
        returnToIdle.canTransitionToSelf = false;

        EditorUtility.SetDirty(controller);
        return true;
    }

    static AnimationClip LoadClip(string assetPath)
    {
        return AssetDatabase.LoadAllAssetsAtPath(assetPath)
            .OfType<AnimationClip>()
            .FirstOrDefault(clip => !clip.name.StartsWith("__preview__"));
    }

    static void EnsureOutputFolders()
    {
        EnsureFolder("Assets", "Resources");
        EnsureFolder("Assets/Resources", "OpponentAnimation");
    }

    static void EnsureFolder(string parent, string child)
    {
        string path = $"{parent}/{child}";
        if (!AssetDatabase.IsValidFolder(path))
            AssetDatabase.CreateFolder(parent, child);
    }

    readonly struct ControllerDefinition
    {
        public readonly string name;
        public readonly string idlePath;
        public readonly string throwPath;

        public ControllerDefinition(string name, string idlePath, string throwPath)
        {
            this.name = name;
            this.idlePath = idlePath;
            this.throwPath = throwPath;
        }
    }
}
