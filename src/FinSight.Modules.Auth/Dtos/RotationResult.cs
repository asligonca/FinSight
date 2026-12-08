namespace FinSight.Modules.Auth.Dtos;

// Refresh sonucunun üç hali. LostRace, Invalid'den AYRIDIR: aynı token'la eşzamanlı iki isteği (iki sekme) ikisi de geçerli bir
// istemciden gelir; kaybeden 401 alır ama tarayıcının cookie'si SİLİNMEZ (kazananın yeni cookie'sini ezmesin).
public enum RefreshOutcome
{
    Rotated,
    Invalid,
    LostRace,
}

// Servis katmanı: rotation sonucu
public sealed record RotationResult(RefreshOutcome Outcome, RotatedSession? Session = null)
{
    public static RotationResult Invalid { get; } = new(RefreshOutcome.Invalid);

    public static RotationResult LostRace { get; } = new(RefreshOutcome.LostRace);

    public static RotationResult Rotated(RotatedSession session) => new(RefreshOutcome.Rotated, session);
}

// Uygulama katmanı (IAuthService.RefreshAsync): access token + cookie'ye yazılacak yeni refresh token ya da hata türü
public sealed record RefreshResult(RefreshOutcome Outcome, AuthSession? Session = null)
{
    public static RefreshResult Invalid { get; } = new(RefreshOutcome.Invalid);

    public static RefreshResult LostRace { get; } = new(RefreshOutcome.LostRace);

    public static RefreshResult Rotated(AuthSession session) => new(RefreshOutcome.Rotated, session);
}
