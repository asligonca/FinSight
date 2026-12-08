using FinSight.SharedKernel.Web;

namespace FinSight.Modules.Auth.Dtos;

// RawToken cookie'ye yazılır, bir daha hiçbir yerden okunamaz (DB'de sadece hash'i var). Log'a sızmasın
public sealed record IssuedRefreshToken(string RawToken, DateTimeOffset ExpiresAt)
{
    public override string ToString() => $"IssuedRefreshToken[rawToken=***, expiresAt={InstantJsonConverter.Format(ExpiresAt)}]";
}
