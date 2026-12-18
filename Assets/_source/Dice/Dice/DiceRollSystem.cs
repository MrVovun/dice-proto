using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

public class DiceRollSystem : SystemBase<BB_Dummy>
{
    [SerializeField, Min(0f)] float opponentThrowReleaseDelay = 0.65f;

    [Header("Dice Audio")]
    [SerializeField] AudioClip diceLaunchSound;
    [SerializeField, Range(0f, 1f)] float diceLaunchVolume = 0.8f;
    [SerializeField] AudioClip diceRollingLoop;
    [SerializeField, Range(0f, 1f)] float diceRollingVolume = 0.55f;
    [SerializeField, Min(0.01f)] float rollingSpeedForFullVolume = 4f;
    [SerializeField] AudioClip[] diceImpactSounds;
    [SerializeField, Range(0f, 1f)] float diceImpactVolume = 0.9f;
    [SerializeField, Min(0f)] float minimumImpactSpeed = 1.25f;
    [SerializeField, Min(0.01f)] float impactSpeedForFullVolume = 7f;
    [SerializeField, Range(0f, 1f)] float diceAudioSpatialBlend = 0.65f;
    [SerializeField, Range(1, 16)] int impactVoiceCount = 8;

    BB_GameState gameState;
    BB_Debug debug;
    BB_GameEvents gameEvents;
    BB_ShopState shopState;

    TablePhysicsRoot _tablePhysicsRoot;
    readonly List<Transform> _playerLauncherMounts = new List<Transform>();
    readonly List<Transform> _opponentLauncherMounts = new List<Transform>();

    readonly List<BaseDie> _activeDice = new List<BaseDie>();
    readonly List<Rigidbody> _activeDiceRB = new List<Rigidbody>();
    readonly Dictionary<BaseDie, bool> _simulationOwnership = new Dictionary<BaseDie, bool>();

    Simulation activeSimulation;
    bool _activeUseDesiredOutcome;
    BB_GameEvents.RoundResult _pendingRoundResult;
    Coroutine _delayedLaunchCoroutine;
    AudioSource _diceLaunchSource;
    AudioSource _diceRollingSource;
    AudioSource[] _diceImpactSources;
    int _nextImpactSource;

    Scene _lastSimulationScene;

    protected override void Awake()
    {
        base.Awake();
        gameState = GetBlackboard(DiceBlackboards.GameState) as BB_GameState;
        debug = GetBlackboard(DiceBlackboards.Debug) as BB_Debug;
        gameEvents = GetBlackboard(DiceBlackboards.GameEvents) as BB_GameEvents;
        shopState = GetBlackboard(DiceBlackboards.ShopState) as BB_ShopState;

        if (debug != null)
        {
            debug.debugLaunchDiceRequest.AddListener(() =>
            {
                DebugSimulate();
            });
        }

        if (gameEvents != null)
        {
            gameEvents.rollDiceRequest.AddListener(OnRollDiceRequested);
            gameEvents.roundScorePresentationComplete.AddListener(ClearRolledDice);
        }

        CreateDiceAudioSources();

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

        bool hasOpponentDice = request.opponentDice != null && request.opponentDice.Count > 0;
        if (hasOpponentDice && opponentThrowReleaseDelay > 0f)
        {
            if (_delayedLaunchCoroutine != null)
                StopCoroutine(_delayedLaunchCoroutine);

            _delayedLaunchCoroutine = StartCoroutine(
                CoLaunchAfterThrow(diceToLaunch, desired, request.useDesiredOutcome, owners));
            return;
        }

        LaunchDice(diceToLaunch, desired, request.useDesiredOutcome, owners);
    }

    IEnumerator CoLaunchAfterThrow(
        List<BaseDie> diceToLaunch,
        List<int> desiredOutcomes,
        bool useDesiredOutcome,
        List<bool> owners)
    {
        yield return new WaitForSeconds(opponentThrowReleaseDelay);
        _delayedLaunchCoroutine = null;
        LaunchDice(diceToLaunch, desiredOutcomes, useDesiredOutcome, owners);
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
        var result = ComputeRoundResult(sim, useDesiredOutcome);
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
            public bool forceVisualOverride;
            public int valueAtLastStep;
            public List<StepData> steps = new List<StepData>();
            public List<ImpactData> impacts = new List<ImpactData>();
        }

        public struct StepData
        {
            public float time;
            public int step;
            public Vector3 position;
            public Quaternion rotation;
        }

        public struct ImpactData
        {
            public int step;
            public Vector3 position;
            public float speed;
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

        public void AddImpact(BaseDie die, ImpactData impact)
        {
            if (!diceData.TryGetValue(die, out DieData data))
                diceData[die] = data = new DieData();

            // A box-shaped die can report several contacts in one physics step.
            // Keep the strongest one so one landing produces one audible hit.
            int lastIndex = data.impacts.Count - 1;
            if (lastIndex >= 0 && data.impacts[lastIndex].step == impact.step)
            {
                if (impact.speed > data.impacts[lastIndex].speed)
                    data.impacts[lastIndex] = impact;
                return;
            }

            data.impacts.Add(impact);
        }
    }

    public void PlaySimulation(Simulation sim, bool useDesiredOutcome, BB_GameEvents.RoundResult roundResult)
    {
        activeSimulation = sim;
        sim.currentTime = 0;
        sim.currentFixedStep = 0;
        _activeUseDesiredOutcome = useDesiredOutcome;
        _pendingRoundResult = roundResult;

        PlayDiceLaunchAudio();
        StartDiceRollingAudio();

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

            if (data.valueOverride.HasValue && (_activeUseDesiredOutcome || data.forceVisualOverride))
                die.transform.rotation = step.rotation * data.valueOverrideOffsetRotation;
            else
                die.transform.rotation = step.rotation;
        }

        PlayDiceImpacts(activeSimulation, activeSimulation.currentFixedStep);
        UpdateDiceRollingAudio(activeSimulation, activeSimulation.currentFixedStep);

        activeSimulation.currentFixedStep++;

        if (activeSimulation.currentFixedStep >= activeSimulation.totalSimSteps)
            CompleteSimulationPlayback();
    }

    void CompleteSimulationPlayback()
    {
        var completedSimulation = activeSimulation;
        activeSimulation = null;
        StopDiceRollingAudio();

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

    BB_GameEvents.RoundResult ComputeRoundResult(Simulation sim, bool useDesiredOutcome)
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
            var physicalDie = die as Die;
            bool isPlayer = false;
            sim.ownership.TryGetValue(die, out isPlayer);

            if (isPlayer)
                playerDiceCount++;
            else
                opponentDiceCount++;

            int value = useDesiredOutcome && data.valueOverride.HasValue
                ? data.valueOverride.Value
                : data.valueAtLastStep;
            int rolledValue = value;

            var upgrade = isPlayer ? die.GetComponent<DieUpgradeState>() : null;
            if (upgrade && upgrade.IsUpgraded && physicalDie)
            {
                int resolvedValue = upgrade.ResolveFace(value, physicalDie.SideCount);
                if (resolvedValue != data.valueAtLastStep)
                {
                    data.valueOverride = resolvedValue;
                    data.valueOverrideOffsetRotation =
                        ComputeRotationSideToSide(physicalDie, data.valueAtLastStep, resolvedValue);
                    data.forceVisualOverride = true;
                }
                value = resolvedValue;
            }

            if (isPlayer && value == 1 && physicalDie && physicalDie.SideCount > 1 &&
                ConsumableRules.HasEffect(
                    shopState != null ? shopState.activeConsumables.Value : null,
                    GameplayItemEffect.FunGame))
            {
                int safeValue = Random.Range(2, physicalDie.SideCount + 1);
                data.valueOverride = safeValue;
                data.valueOverrideOffsetRotation =
                    ComputeRotationSideToSide(physicalDie, data.valueAtLastStep, safeValue);
                data.forceVisualOverride = true;
                value = safeValue;
            }

            // Consumables resolve after die upgrades, so upgrade rewards must use
            // the final face that will actually be scored.
            if (upgrade && upgrade.IsUpgraded)
            {
                int upgradeScoreBonus = upgrade.GetScoreBonus(
                    value,
                    gameState != null ? gameState.currentRound.Value : 1);
                result.playerUpgradeScoreBonus += upgradeScoreBonus;
                result.playerUpgradeCurrencyBonus += upgrade.GetWinCurrencyBonus(value);
                if (upgradeScoreBonus != 0)
                {
                    result.scoreContributions.Add(new BB_GameEvents.ScoreContribution
                    {
                        isPlayer = true,
                        amount = upgradeScoreBonus,
                        source = upgrade.DisplayName,
                        anchorDie = die
                    });
                }
            }

            result.diceResults.Add(new BB_GameEvents.DieScoreResult
            {
                die = die,
                isPlayer = isPlayer,
                rolledValue = rolledValue,
                resolvedValue = value
            });

            if (isPlayer)
                result.playerValues.Add(value);
            else
                result.opponentValues.Add(value);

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
        else
            playerTotal = Mathf.Max(0, playerTotal + result.playerUpgradeScoreBonus);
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
        DestroyRolledDiceObjects();

        Simulation sim = new Simulation();
        int currentSimulationStep = 0;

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

            var logicalUpgrade = die.GetComponent<DieUpgradeState>();
            if (logicalUpgrade && logicalUpgrade.IsUpgraded)
            {
                var physicalUpgrade = physical.GetComponent<DieUpgradeState>();
                if (!physicalUpgrade)
                    physicalUpgrade = physical.gameObject.AddComponent<DieUpgradeState>();
                physicalUpgrade.CopyFrom(logicalUpgrade);
            }

            SceneManager.MoveGameObjectToScene(physical.gameObject, _lastSimulationScene);
            var rigidbody = physical.GetComponent<Rigidbody>();
            rigidbody.Move(mount.position, mount.rotation);
            _activeDice.Add(physical);
            _activeDiceRB.Add(rigidbody);
            _simulationOwnership[physical] = isPlayer;

            var impactCapture = physical.gameObject.AddComponent<DiceImpactCapture>();
            impactCapture.onImpact = collision =>
            {
                float speed = collision.relativeVelocity.magnitude;
                Vector3 position = collision.contactCount > 0
                    ? collision.GetContact(0).point
                    : physical.transform.position;
                sim.AddImpact(physical, new Simulation.ImpactData
                {
                    step = currentSimulationStep,
                    position = position,
                    speed = speed
                });
            };
            GenerateLaunchImpulseOnDie(physical, mount);
        }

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
            currentSimulationStep = simSteps;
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

    /// <summary>Removes the physical dice from the completed roll after score presentation.</summary>
    public void ClearRolledDice()
    {
        if (activeSimulation != null)
            return;

        DestroyRolledDiceObjects();
    }

    void DestroyRolledDiceObjects()
    {
        for (int i = 0; i < _activeDice.Count; i++)
        {
            if (_activeDice[i])
                Destroy(_activeDice[i].gameObject);
        }

        _activeDice.Clear();
        _activeDiceRB.Clear();
        _simulationOwnership.Clear();
    }

    void CreateDiceAudioSources()
    {
        _diceLaunchSource = CreateDiceAudioSource("Dice Launch Audio", 0f, false);
        _diceRollingSource = CreateDiceAudioSource("Dice Rolling Audio", diceAudioSpatialBlend, true);

        int voiceCount = Mathf.Clamp(impactVoiceCount, 1, 16);
        _diceImpactSources = new AudioSource[voiceCount];
        for (int i = 0; i < voiceCount; i++)
            _diceImpactSources[i] = CreateDiceAudioSource($"Dice Impact Audio {i + 1}", diceAudioSpatialBlend, false);
    }

    AudioSource CreateDiceAudioSource(string sourceName, float spatialBlend, bool loop)
    {
        var audioObject = new GameObject(sourceName);
        audioObject.transform.SetParent(transform, false);
        var source = audioObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.loop = loop;
        source.spatialBlend = spatialBlend;
        return source;
    }

    void PlayDiceLaunchAudio()
    {
        if (_diceLaunchSource && diceLaunchSound)
            _diceLaunchSource.PlayOneShot(diceLaunchSound, diceLaunchVolume);
    }

    void StartDiceRollingAudio()
    {
        if (!_diceRollingSource || !diceRollingLoop)
            return;

        _diceRollingSource.clip = diceRollingLoop;
        _diceRollingSource.volume = 0f;
        _diceRollingSource.Play();
    }

    void UpdateDiceRollingAudio(Simulation simulation, int stepIndex)
    {
        if (!_diceRollingSource || !_diceRollingSource.isPlaying || simulation == null || stepIndex <= 0)
            return;

        float totalSpeed = 0f;
        int movingDice = 0;
        Vector3 averagePosition = Vector3.zero;
        foreach (var pair in simulation.diceData)
        {
            var steps = pair.Value.steps;
            if (stepIndex >= steps.Count)
                continue;

            float speed = Vector3.Distance(steps[stepIndex].position, steps[stepIndex - 1].position) /
                          Mathf.Max(simulation.simTimeStep, 0.0001f);
            totalSpeed += speed;
            averagePosition += steps[stepIndex].position;
            movingDice++;
        }

        if (movingDice == 0)
            return;

        averagePosition /= movingDice;
        _diceRollingSource.transform.position = averagePosition;
        float averageSpeed = totalSpeed / movingDice;
        float targetVolume = Mathf.Clamp01(averageSpeed / rollingSpeedForFullVolume) * diceRollingVolume;
        _diceRollingSource.volume = Mathf.MoveTowards(
            _diceRollingSource.volume, targetVolume, Time.fixedDeltaTime * 5f);
    }

    void StopDiceRollingAudio()
    {
        if (!_diceRollingSource)
            return;

        _diceRollingSource.Stop();
        _diceRollingSource.volume = 0f;
    }

    void PlayDiceImpacts(Simulation simulation, int stepIndex)
    {
        if (simulation == null || diceImpactSounds == null || diceImpactSounds.Length == 0 ||
            _diceImpactSources == null || _diceImpactSources.Length == 0)
            return;

        foreach (var pair in simulation.diceData)
        {
            var impacts = pair.Value.impacts;
            for (int i = 0; i < impacts.Count; i++)
            {
                var impact = impacts[i];
                if (impact.step < stepIndex)
                    continue;
                if (impact.step > stepIndex)
                    break;
                if (impact.speed < minimumImpactSpeed)
                    continue;

                PlayDiceImpact(impact);
            }
        }
    }

    void PlayDiceImpact(Simulation.ImpactData impact)
    {
        AudioClip clip = diceImpactSounds[Random.Range(0, diceImpactSounds.Length)];
        if (!clip)
            return;

        var source = _diceImpactSources[_nextImpactSource];
        _nextImpactSource = (_nextImpactSource + 1) % _diceImpactSources.Length;
        source.transform.position = impact.position;
        float strength = Mathf.InverseLerp(minimumImpactSpeed, impactSpeedForFullVolume, impact.speed);
        source.PlayOneShot(clip, Mathf.Lerp(diceImpactVolume * 0.25f, diceImpactVolume, strength));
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

    void OnDestroy()
    {
        if (gameEvents != null)
        {
            gameEvents.rollDiceRequest.RemoveListener(OnRollDiceRequested);
            gameEvents.roundScorePresentationComplete.RemoveListener(ClearRolledDice);
        }

        if (_delayedLaunchCoroutine != null)
            StopCoroutine(_delayedLaunchCoroutine);

        StopDiceRollingAudio();
    }
}

sealed class DiceImpactCapture : MonoBehaviour
{
    public System.Action<Collision> onImpact;

    void OnCollisionEnter(Collision collision)
    {
        onImpact?.Invoke(collision);
    }
}
