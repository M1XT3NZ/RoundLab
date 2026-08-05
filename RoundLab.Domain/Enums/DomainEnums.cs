namespace RoundLab.Domain.Enums;

public enum TeamSide
{
    Unknown = 0,
    Spectator = 1,
    Terrorist = 2,
    CounterTerrorist = 3
}

public enum RoundWinReason
{
    Unknown = 0,
    Elimination = 1,
    BombExploded = 2,
    BombDefused = 3,
    TimeExpired = 4,
    HostageRescued = 5,
    TargetSaved = 6
}

public enum ParseStatus
{
    Pending = 0,
    Parsing = 1,
    Completed = 2,
    Failed = 3,
    Cancelled = 4
}

public enum AnnotationCategory
{
    Mistake = 0,
    GoodPlay = 1,
    Utility = 2,
    Rotation = 3,
    Communication = 4,
    Question = 5,
    Strategy = 6
}

public enum DemoEventType
{
    RoundStart = 0,
    FreezeTimeEnd = 1,
    RoundEnd = 2,
    Kill = 3,
    Assist = 4,
    Damage = 5,
    WeaponFire = 6,
    GrenadeThrow = 7,
    GrenadeDetonate = 8,
    Flash = 9,
    BombPickup = 10,
    BombDrop = 11,
    BombPlant = 12,
    BombDefuse = 13,
    BombExplosion = 14,
    PlayerDeath = 15,
    Annotation = 16,
    BulletImpact = 17,
    BombBeginPlant = 18,
    BombBeginDefuse = 19,
    BombAbortPlant = 20,
    BombAbortDefuse = 21
}

public enum UtilityType
{
    Unknown = 0,
    Flashbang = 1,
    HeGrenade = 2,
    Smoke = 3,
    Molotov = 4,
    Incendiary = 5,
    Decoy = 6
}

public enum BombSite
{
    Unknown = 0,
    A = 1,
    B = 2
}

public enum DemoRecordingKind
{
    Unknown = 0,
    Gotv = 1,
    Pov = 2
}
