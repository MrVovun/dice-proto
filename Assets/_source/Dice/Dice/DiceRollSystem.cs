using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

public class DiceRollSystem : SystemBase<BB_Dummy>
{
    BB_GameState gameState;
    BB_Debug debug;
    BB_GameEvents gameEvents;

    TablePhysicsRoot _tablePhysicsRoot;
    readonly List<Transform> _playerLauncherMounts = new List<Transform>();
    readonly List<Transform> _opponentLauncherMounts = new List<Transform>();

    readonly List<BaseDie> _activeDice = new List<BaseDie>();
    readonly List<Rigidbody> _activeDiceRB = new List<Rigidbody>();
    readonly Dictionary<BaseDie, bool> _simulationOwnership = new Dictionary<BaseDie, bool>();

    Simulation activeSimulation;
    bool _activeUseDesiredOutcome;
    BB_GameEvents.RoundResult _pendingRoundResult;

    Scene _lastSimulationScene;

    protected override void Awake()
    {
        base.Awake();
        gameState = GetBlackboard(DiceBlackboards.GameState) as BB_GameState;
        debug = GetBlackboard(DiceBlackboards.Debug) as BB_Debug;
        gameEvents = GetBlackboard(DiceBlackboards.GameEvents) as BB_GameEvents;

        if (debug != null)
        {
            debug.debugLaunchDiceRequest.AddListener(() =>
            {
                DebugSimulate();
            });
        }

        if (gameEvents != null)
            gameEvents.rollDiceRequest.AddListener(OnRollDiceRequested);

        _tablePhysicsRoot = FindFirstObjectByType<TablePhysicsRoot>();
        CacheLauncherMounts();

        _lastSimulationScene = SceneManager.CreateScene("simulationScene", new CreateSceneParameters() { localPhysicsMode = LocalPhysicsMode.Physics3D });

        if (_tablePhysicsRoot != null && _tablePhysicsRoot.tableCollision != null)
        {
            var tableCollisionPosition = _tablePhysicsRoot.tableCollision.transform.position;
            var tableCollisionClone = GameObject.Instantiate(_tablePhysicsRoot.tableCollision);
            tableCollisionClone.transform.parent = null;
            SceneManager.MoveGameObjectToScene(tableCollisionClone, _lastSimulationScene);
            tableCollisionClone.transform.position = tableCollisionPosition;
        }
    }

    void CacheLauncherMounts()
    {
        _playerLauncherMounts.Clear();
        _opponentLauncherMounts.Clear();

        if (_tablePhysicsRoot == null)
            return;

        AddChildMounts(_tablePhysicsRoot.impulseArrayRoot, _playerLauncherMounts);
        AddChildMounts(_tablePhysicsRoot.opponentImpulseArrayRoot, _opponentLauncherMounts);
    }

    static void AddChildMounts(GameObject root, List<Transform> target)
    {
        if (root == null)
            return;

        var t = root.transform;
        for (int i = 0; i < t.childCount; i++)
            target.Add(t.GetChild(i));
    }

    void OnRollDiceRequested(BB_GameEvents.RollDiceRequest request)
    {
        if (request == null)
            return;

        List<BaseDie> diceToLaunch = new List<BaseDie>();
        List<int> desired = new List<int>();
        List<bool> owners = new List<bool>();

        if (request.playerDice != null)
        {
            for (int i = 0; i < request.playerDice.Count; i++)
            {
                diceToLaunch.Add(request.playerDice[i]);
                owners.Add(true);
                if (request.desiredPlayerValues != null && i < request.desiredPlayerValues.Count)
                    desired.Add(request.desiredPlayerValues[i]);
            }
        }

        if (request.opponentDice != null)
        {
            for (int i = 0; i < request.opponentDice.Count; i++)
            {
                diceToLaunch.Add(request.opponentDice[i]);
                owners.Add(false);
                if (request.desiredOpponentValues != null && i < request.desiredOpponentValues.Count)
                    desired.Add(request.desiredOpponentValues[i]);
            }
        }

        LaunchDice(diceToLaunch, desired, request.useDesiredOutcome, owners);
    }

    void DebugSimulate()
    {
        if (debug == null || debug.debugPopulatePlayerSelection == null || debug.debugPopulatePlayerSelection.Value == null)
            return;

        List<BaseDie> debugDice = new List<BaseDie>();
        List<int> desiredOutcomes = new List<int>();
        List<bool> owners = new List<bool>();

        for (int i = 0; i < debug.debugPopulatePlayerSelection.Value.Count; i++)
        {
            var launchSettings = debug.debugPopulatePlayerSelection.Value[i];
            debugDice.Add(launchSettings.die);
            desiredOutcomes.Add(launchSettings.desiredOutcome);
            owners.Add(true);
        }

        LaunchDice(debugDice, desiredOutcomes, debug.useDesiredOutcome.Value, owners);
    }

    void LaunchDice(List<BaseDie> diceToLaunch, List<int> desiredOutcomes, bool useDesiredOutcome, List<bool> ownerIsPlayer = null)
    {
        if (diceToLaunch == null)
            diceToLaunch = new List<BaseDie>();

        if (desiredOutcomes == null)
            desiredOutcomes = new List<int>();

        var layout = GenerateLauncherLayout(diceToLaunch, ownerIsPlayer);
        var sim = Simulate(layout);
        OverrideValues(sim, desiredOutcomes);
        var result = ComputeRoundResult(sim);
        PlaySimulation(sim, useDesiredOutcome, result);
    }

    public class LauncherLayout
    {
        public struct Entry
        {
            public Die die;
            public bool isPlayer;
            public Transform mount;
        }

        public readonly List<Entry> entries = new List<Entry>();
    }

    public class Simulation
    {
        public float totalSimTime;
        public float currentTime;

        public float totalSimSteps;
        public int currentFixedStep;

        public float simTimeStep;

        public class DieData
        {
            public int? valueOverride;
            public Quaternion valueOverrideOffsetRotation;
            public int valueAtLastStep;
            public List<StepData> steps = new List<StepData>();
        }

        public struct StepData
        {
            public float time;
            public int step;
            public Vector3 position;
            public Quaternion rotation;
        }

        public readonly Dictionary<BaseDie, DieData> diceData = new Dictionary<BaseDie, DieData>();
        public readonly Dictionary<BaseDie, bool> ownership = new Dictionary<BaseDie, bool>();

        public void Add(BaseDie die, StepData step)
        {
            if (!diceData.TryGetValue(die, out DieData data))
                diceData[die] = data = new DieData();
            data.steps.Add(step);
        }

        public void SetOwner(BaseDie die, bool isPlayer)
        {
            ownership[die] = isPlayer;
        }
    }

    public void PlaySimulation(Simulation sim, bool useDesiredOutcome, BB_GameEvents.RoundResult roundResult)
    {
        activeSimulation = sim;
        sim.currentTime = 0;
        sim.currentFixedStep = 0;
        _activeUseDesiredOutcome = useDesiredOutcome;
        _pendingRoundResult = roundResult;

        string values = "Dice Values: ";
        foreach (var pair in sim.diceData)
            values += pair.Value.valueAtLastStep + " ,";
        Debug.Log(values);
    }

    protected override void FixedUpdate()
    {
        base.Update();

        if (activeSimulation == null)
            return;

        if (activeSimulation.totalSimSteps <= 0)
        {
            CompleteSimulationPlayback();
            return;
        }

        if (activeSimulation.currentFixedStep >= activeSimulation.totalSimSteps)
        {
            CompleteSimulationPlayback();
            return;
        }

        foreach (var pair in activeSimulation.diceData)
        {
            var die = pair.Key;
            var data = pair.Value;
            var step = data.steps[activeSimulation.currentFixedStep];
            die.transform.position = step.position;

            if (data.valueOverride.HasValue && _activeUseDesiredOutcome)
                die.transform.rotation = step.rotation * data.valueOverrideOffsetRotation;
            else
                die.transform.rotation = step.rotation;
        }

        activeSimulation.currentFixedStep++;

        if (activeSimulation.currentFixedStep >= activeSimulation.totalSimSteps)
            CompleteSimulationPlayback();
    }

    void CompleteSimulationPlayback()
    {
        var completedSimulation = activeSimulation;
        activeSimulation = null;

        if (gameEvents != null && _pendingRoundResult != null)
        {
            using (gameEvents.Scope(this))
                gameEvents.rollResult.Invoke(_pendingRoundResult, this);
        }

        _pendingRoundResult = null;

        if (gameState != null && completedSimulation != null)
        {
            using (gameState.Scope(this))
                gameState.diceRollComplete.Invoke(this);
        }
    }

    BB_GameEvents.RoundResult ComputeRoundResult(Simulation sim)
    {
        if (sim == null)
            return null;

        BB_GameEvents.RoundResult result = new BB_GameEvents.RoundResult();
        int playerTotal = 0;
        int opponentTotal = 0;
        bool playerBust = false;
        bool opponentBust = false;
        int playerDiceCount = 0;
        int opponentDiceCount = 0;

        foreach (var pair in sim.diceData)
        {
            var die = pair.Key;
            var data = pair.Value;
            bool isPlayer = false;
            sim.ownership.TryGetValue(die, out isPlayer);

            if (isPlayer)
                playerDiceCount++;
            else
                opponentDiceCount++;

            int value = data.valueAtLastStep;
            if (value == 1)
            {
                if (isPlayer)
                    playerBust = true;
                else
                    opponentBust = true;
            }

            if (isPlayer)
                playerTotal += value;
            else
                opponentTotal += value;
        }

        if (playerBust)
            playerTotal = 0;
        if (opponentBust)
            opponentTotal = 0;

        result.playerTotal = playerTotal;
        result.opponentTotal = opponentTotal;
        result.playerBust = playerBust;
        result.opponentBust = opponentBust;
        result.playerDiceCount = playerDiceCount;
        result.opponentDiceCount = opponentDiceCount;
        return result;
    }

    public void OverrideValues(Simulation sim, List<int> values)
    {
        for (int i = 0; i < values.Count; i++)
        {
            if (values[i] == 0)
                continue;

            int desiredValue = values[i];

            foreach (var pair in sim.diceData)
            {
                var basedie = pair.Key;
                var data = pair.Value;

                if (data.valueOverride.HasValue)
                    continue;

                if (data.valueAtLastStep == desiredValue)
                {
                    data.valueOverrideOffsetRotation = Quaternion.identity;
                    data.valueOverride = desiredValue;
                    break;
                }

                if (basedie is Die die)
                {
                    if (desiredValue != data.valueAtLastStep && desiredValue <= (int)die.Sides)
                    {
                        data.valueOverrideOffsetRotation = ComputeRotationSideToSide(die, data.valueAtLastStep, desiredValue);
                        data.valueOverride = desiredValue;
                        break;
                    }
                }
            }
        }
    }

    public Quaternion ComputeRotationSideToSide(Die die, int from, int to)
    {
        die.transform.rotation = Quaternion.identity;
        var t = die.SideComponents[to - 1].transform.forward;
        var f = die.SideComponents[from - 1].transform.forward;
        return Quaternion.FromToRotation(t, f);
    }

    public Simulation Simulate(LauncherLayout layout)
    {
        for (int i = 0; i < _activeDice.Count; i++)
        {
            if (_activeDice[i])
                Destroy(_activeDice[i].gameObject);
        }

        _activeDice.Clear();
        _activeDiceRB.Clear();
        _simulationOwnership.Clear();

        for (int i = 0; i < layout.entries.Count; i++)
        {
            var entry = layout.entries[i];
            var mount = entry.mount;
            var die = entry.die;
            if (!die || mount == null)
                continue;

            bool isPlayer = entry.isPlayer;

            Die sourceDie = die;
            var spawnSource = die.GetComponent<DieSpawnSource>();
            if (spawnSource != null && spawnSource.sourcePrefab != null)
                sourceDie = spawnSource.sourcePrefab;

            var physical = GameObject.Instantiate(sourceDie.gameObject).GetComponent<Die>();
            if (sourceDie == die)
                physical.transform.localScale = die.transform.lossyScale;

            SceneManager.MoveGameObjectToScene(physical.gameObject, _lastSimulationScene);
            var rigidbody = physical.GetComponent<Rigidbody>();
            rigidbody.Move(mount.position, mount.rotation);
            _activeDice.Add(physical);
            _activeDiceRB.Add(rigidbody);
            _simulationOwnership[physical] = isPlayer;
            GenerateLaunchImpulseOnDie(physical, mount);
        }

        Simulation sim = new Simulation();

        bool allAsleep()
        {
            bool asleep = true;
            for (int i = 0; i < _activeDice.Count; i++)
                asleep &= _activeDiceRB[i].IsSleeping();
            return asleep;
        }

        float maxSimTime = 10f;
        float simTime = 0f;
        int simSteps = 0;
        float fixedStep = Time.fixedDeltaTime;

        PhysicsScene simulationPhysicsScene = _lastSimulationScene.GetPhysicsScene();

        while (!allAsleep() && simTime < maxSimTime)
        {
            simulationPhysicsScene.Simulate(fixedStep);
            for (int i = 0; i < _activeDiceRB.Count; i++)
            {
                var rb = _activeDiceRB[i];
                var die = _activeDice[i];
                sim.Add(die, new Simulation.StepData()
                {
                    position = rb.position,
                    rotation = rb.rotation,
                    step = simSteps,
                    time = simTime
                });

                if (_simulationOwnership.TryGetValue(die, out bool owner))
                    sim.SetOwner(die, owner);
            }

            simSteps++;
            simTime += fixedStep;
        }

        for (int i = 0; i < _activeDice.Count; i++)
        {
            var d = _activeDice[i] as Die;
            float maxDot = -2f;
            DieSideComponent maxDotSide = null;
            for (int s = 0; s < d.SideComponents.Length; s++)
            {
                var c = d.SideComponents[s];
                float dot = Vector3.Dot(Vector3.up, c.transform.forward);
                if (dot > maxDot)
                {
                    maxDot = dot;
                    maxDotSide = c;
                }
            }

            sim.diceData[d].valueAtLastStep = maxDotSide.SideValue;
        }

        for (int i = 0; i < _activeDice.Count; i++)
        {
            for (int c = 0; c < _activeDice[i].allColliders.Count; c++)
                Destroy(_activeDice[i].allColliders[c]);
            Destroy(_activeDiceRB[i]);
        }

        _activeDiceRB.Clear();
        _simulationOwnership.Clear();

        sim.totalSimTime = simTime;
        sim.totalSimSteps = simSteps;
        sim.simTimeStep = fixedStep;
        return sim;
    }

    public LauncherLayout GenerateLauncherLayout(List<BaseDie> list, List<bool> owners = null)
    {
        LauncherLayout layout = new LauncherLayout();

        List<Die> playerDice = new List<Die>();
        List<Die> opponentDice = new List<Die>();

        for (int i = 0; i < list.Count; i++)
        {
            var die = list[i] as Die;
            if (!die)
                continue;

            bool isPlayer = owners != null && i < owners.Count ? owners[i] : true;
            if (isPlayer)
                playerDice.Add(die);
            else
                opponentDice.Add(die);
        }

        bool hasSeparateOpponentLauncher = _opponentLauncherMounts.Count > 0;
        if (!hasSeparateOpponentLauncher)
        {
            List<Die> merged = new List<Die>(playerDice.Count + opponentDice.Count);
            List<bool> mergedOwners = new List<bool>(playerDice.Count + opponentDice.Count);

            for (int i = 0; i < playerDice.Count; i++)
            {
                merged.Add(playerDice[i]);
                mergedOwners.Add(true);
            }

            for (int i = 0; i < opponentDice.Count; i++)
            {
                merged.Add(opponentDice[i]);
                mergedOwners.Add(false);
            }

            AddEntriesToLayout(layout, merged, mergedOwners, _playerLauncherMounts, "shared");
            return layout;
        }

        AddEntriesToLayout(layout, playerDice, true, _playerLauncherMounts, "player");
        AddEntriesToLayout(layout, opponentDice, false, _opponentLauncherMounts, "opponent");
        return layout;
    }

    void AddEntriesToLayout(LauncherLayout layout, List<Die> dice, bool isPlayer, List<Transform> mounts, string label)
    {
        if (dice == null || dice.Count == 0 || mounts == null || mounts.Count == 0)
            return;

        dice.Shuffle();
        List<Transform> shuffledMounts = new List<Transform>(mounts);
        shuffledMounts.Shuffle();

        int count = Mathf.Min(dice.Count, shuffledMounts.Count);
        if (dice.Count > shuffledMounts.Count)
            Debug.LogWarning($"DiceRollSystem: {label} dice ({dice.Count}) exceed {label} launcher mounts ({shuffledMounts.Count}), truncating.");

        for (int i = 0; i < count; i++)
        {
            layout.entries.Add(new LauncherLayout.Entry()
            {
                die = dice[i],
                isPlayer = isPlayer,
                mount = shuffledMounts[i]
            });
        }
    }

    void AddEntriesToLayout(LauncherLayout layout, List<Die> dice, List<bool> owners, List<Transform> mounts, string label)
    {
        if (dice == null || dice.Count == 0 || mounts == null || mounts.Count == 0)
            return;

        List<int> indexOrder = new List<int>(dice.Count);
        for (int i = 0; i < dice.Count; i++)
            indexOrder.Add(i);
        indexOrder.Shuffle();

        List<Transform> shuffledMounts = new List<Transform>(mounts);
        shuffledMounts.Shuffle();

        int count = Mathf.Min(indexOrder.Count, shuffledMounts.Count);
        if (indexOrder.Count > shuffledMounts.Count)
            Debug.LogWarning($"DiceRollSystem: {label} dice ({indexOrder.Count}) exceed {label} launcher mounts ({shuffledMounts.Count}), truncating.");

        for (int i = 0; i < count; i++)
        {
            int idx = indexOrder[i];
            bool isPlayer = owners != null && idx < owners.Count ? owners[idx] : true;
            layout.entries.Add(new LauncherLayout.Entry()
            {
                die = dice[idx],
                isPlayer = isPlayer,
                mount = shuffledMounts[i]
            });
        }
    }

    public void GenerateLaunchImpulseOnDie(Die die, Transform mount)
    {
        Rigidbody rb = die.GetComponent<Rigidbody>();
        var impulseSettings = die.impulseSettings;
        Vector3 finalForce;

        float forceDeviation = Random.Range(0, impulseSettings.forceRandomDeviation);
        if (impulseSettings.randomize)
        {
            Vector2 directionDeviation = Random.insideUnitCircle * impulseSettings.randomDeviation;
            finalForce = (Vector3.forward + new Vector3(directionDeviation.x, directionDeviation.y, 0)) * (impulseSettings.force + forceDeviation);
        }
        else
        {
            finalForce = Vector3.forward * (impulseSettings.force + forceDeviation);
        }

        finalForce = mount.TransformDirection(finalForce);
        rb.AddForce(finalForce, impulseSettings.forceMode);

        float finalAngularForce = impulseSettings.angularForce + Random.Range(0, impulseSettings.angularForceRandomDeviation);
        rb.AddRelativeTorque(Random.insideUnitSphere.normalized * finalAngularForce, impulseSettings.forceMode);
    }
}
