namespace FinSight.Modules.Auth.Dtos;

public enum RefreshOutcome
{
    Rotated,
    Invalid,
    LostRace,
}

public sealed record RotationResult(RefreshOutcome Outcome, RotatedSession? Session = null)
{
    public static RotationResult Invalid { get; } = new(RefreshOutcome.Invalid);

    public static RotationResult LostRace { get; } = new(RefreshOutcome.LostRace);

    public static RotationResult Rotated(RotatedSession session) => new(RefreshOutcome.Rotated, session);
}

public sealed record RefreshResult(RefreshOutcome Outcome, AuthSession? Session = null)
{
    public static RefreshResult Invalid { get; } = new(RefreshOutcome.Invalid);

    public static RefreshResult LostRace { get; } = new(RefreshOutcome.LostRace);

    public static RefreshResult Rotated(AuthSession session) => new(RefreshOutcome.Rotated, session);
}
