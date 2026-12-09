using FinSight.SharedKernel.Web;

namespace FinSight.Modules.Auth.Dtos;

public sealed record IssuedRefreshToken(string RawToken, DateTimeOffset ExpiresAt)
{
    public override string ToString() => $"IssuedRefreshToken[rawToken=***, expiresAt={InstantJsonConverter.Format(ExpiresAt)}]";
}
