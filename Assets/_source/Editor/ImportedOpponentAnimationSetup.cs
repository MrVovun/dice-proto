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
    const string SharedAvatarPath = "Assets/_Assets/Enemies/employee/source/untitled/rigged.fbx";
    const string ShopkeeperIdlePath = "Assets/_Assets/Animation/JesterShopIdle.fbx";
    const string ShopkeeperShootPath = "Assets/_Assets/Animation/EmployeeDeathJester.fbx";
    const string OpponentDeathPath = "Assets/_Assets/Animation/EmployeeDeathEmployee.fbx";

    static readonly ControllerDefinition[] Definitions =
    {
        new ControllerDefinition(
            "Whisperer",
            "Assets/_Assets/Animation/SittingWhisperer.fbx",
            "Assets/_Assets/Animation/Throwing Dice.fbx",
            OpponentDeathPath),
        new ControllerDefinition(
            "Jester",
            "Assets/_Assets/Animation/SittingJester.fbx",
            "Assets/_Assets/Animation/Throwing Dice (1).fbx"),
        new ControllerDefinition(
            "Employee",
            "Assets/_Assets/Animation/SittingEmployee.fbx",
            "Assets/_Assets/Animation/Throwing Dice (2).fbx",
            OpponentDeathPath)
    };

    static ImportedOpponentAnimationSetup()
    {
        EditorApplication.delayCall += EnsureControllersExist;
    }

    [MenuItem("Tools/Psycho Dice/Rebuild Imported Opponent Animations")]
    public static void RebuildControllers()
    {
        ConfigureExecutionClips();
        EnsureOutputFolders();
        for (int i = 0; i < Definitions.Length; i++)
            BuildController(Definitions[i], true);
        BuildShopkeeperController(true);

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
        createdAny |= BuildShopkeeperController(false);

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
        var loseClip = string.IsNullOrEmpty(definition.losePath)
            ? null
            : LoadClip(definition.losePath);
        if (idle == null || throwClip == null || (!string.IsNullOrEmpty(definition.losePath) && loseClip == null))
        {
            Debug.LogError(
                $"Cannot build {definition.name} animation controller. " +
                $"Idle='{definition.idlePath}', Throw='{definition.throwPath}', Lose='{definition.losePath}'.");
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

        if (loseClip != null)
        {
            // AnimationSystem plays this state directly when the player wins.
            // It deliberately has no return transition: the defeated body holds
            // its final pose until the execution sequence hides it.
            var loseState = stateMachine.AddState("EnemyLose");
            loseState.motion = loseClip;
            loseState.writeDefaultValues = true;
        }

        EditorUtility.SetDirty(controller);
        return true;
    }

    static bool BuildShopkeeperController(bool rebuild)
    {
        const string controllerName = "ShopkeeperJester";
        string controllerPath = $"{OutputRoot}/{controllerName}.controller";
        var existing = AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath);
        if (existing != null && !rebuild)
            return false;

        var idle = LoadClip(ShopkeeperIdlePath);
        var shoot = LoadClip(ShopkeeperShootPath);
        if (idle == null || shoot == null)
        {
            Debug.LogError(
                $"Cannot build {controllerName} animation controller. " +
                $"Idle='{ShopkeeperIdlePath}', Shoot='{ShopkeeperShootPath}'.");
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

        var shootState = stateMachine.AddState("Shoot");
        shootState.motion = shoot;
        shootState.writeDefaultValues = true;

        var returnToIdle = shootState.AddTransition(idleState);
        returnToIdle.hasExitTime = true;
        returnToIdle.exitTime = 0.98f;
        returnToIdle.hasFixedDuration = true;
        returnToIdle.duration = 0.08f;
        returnToIdle.canTransitionToSelf = false;

        EditorUtility.SetDirty(controller);
        return true;
    }

    static void ConfigureExecutionClips()
    {
        var sharedAvatar = AssetDatabase.LoadAllAssetsAtPath(SharedAvatarPath)
            .OfType<Avatar>()
            .FirstOrDefault();
        if (sharedAvatar == null)
        {
            Debug.LogError($"Cannot configure execution clips: no Avatar found at '{SharedAvatarPath}'.");
            return;
        }

        ConfigureHumanoidClip(ShopkeeperIdlePath, sharedAvatar, true);
        ConfigureHumanoidClip(ShopkeeperShootPath, sharedAvatar, false);
        ConfigureHumanoidClip(OpponentDeathPath, sharedAvatar, false);
    }

    static void ConfigureHumanoidClip(string assetPath, Avatar sharedAvatar, bool loop)
    {
        var importer = AssetImporter.GetAtPath(assetPath) as ModelImporter;
        if (importer == null)
        {
            Debug.LogError($"Cannot configure animation FBX '{assetPath}'.");
            return;
        }

        importer.importAnimation = true;
        importer.animationType = ModelImporterAnimationType.Human;
        importer.avatarSetup = ModelImporterAvatarSetup.CopyFromOther;
        importer.sourceAvatar = sharedAvatar;

        var clips = importer.clipAnimations;
        if (clips == null || clips.Length == 0)
            clips = importer.defaultClipAnimations;

        for (int i = 0; i < clips.Length; i++)
        {
            clips[i].loopTime = loop;
            clips[i].loopPose = loop;
            clips[i].lockRootRotation = true;
            clips[i].lockRootHeightY = true;
            clips[i].lockRootPositionXZ = true;
        }

        importer.clipAnimations = clips;
        importer.SaveAndReimport();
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
        public readonly string losePath;

        public ControllerDefinition(string name, string idlePath, string throwPath, string losePath = null)
        {
            this.name = name;
            this.idlePath = idlePath;
            this.throwPath = throwPath;
            this.losePath = losePath;
        }
    }
}
