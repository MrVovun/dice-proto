public enum GameLoopState
{
    Menu,
    Playing,
    Paused
}

public enum RunState
{
    WaitingToStartRun,
    NewRunStarted,
    RunInProgress,
    RunEnded
}

public enum AnteState
{
    NewAnteStarted,
    IntroductionStarted,
    Preparation,
    StartingNewMatch,
    AnteEnded
}

public enum MatchState
{
    MatchStarted,
    RoundStart,
    RoundDeclaration,
    RoundDiceRoll,
    RoundEnd,
    Shopping,
    MatchEnded,
    TableRuleSelection,
}

public enum Result
{
    Win,
    Loss
}

public enum GlobalUIState
{
    MainMenu,
    Playing,
}

public enum MainMenuUIState
{
    MainMenu,
    Settings,
    Credits
}

public enum PlayingUIState
{
    Declaration,
    DiceRoll,
    Pause,
}

public enum CameraState
{
    ControlledByCutscene,
    FreeViewTable,
    LockedOnTable,
    LockedOnJester,
    LockedOnDiceRoll,
    WhispererKillCam,
    JesterKillCam,
}

public enum DieSides
{
    D4 = 4,
    D6 = 6,
    D8 = 8,
    D10 = 10,
    D12 = 12,
    D20 = 20
}

public enum OpponentId
{
    None = 0,
    Employee = 1,
    Jester = 2,
    Whisperer = 3,
    SmokeEater = 4
}
