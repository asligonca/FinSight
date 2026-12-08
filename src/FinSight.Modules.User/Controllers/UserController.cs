using System.Text.Json;
using FinSight.Modules.User.Dtos;
using FinSight.Modules.User.Services;
using FinSight.SharedKernel.Security;
using Microsoft.AspNetCore.Mvc;

namespace FinSight.Modules.User.Controllers;

[ApiController]
[Route("api/users")]
public sealed class UserController(IUserService userService, ProfilePatchParser profilePatchParser, ICurrentUser currentUser) : ControllerBase
{
    // Kim olduğun SADECE imzalı token'dan gelir, URL'den/gövdeden değil (Ders 41)
    [AcceptVerbs("GET", "HEAD", Route = "me")]
    public async Task<ActionResult<UserProfile>> Me(CancellationToken cancellationToken)
        => await userService.GetProfileAsync(currentUser.UserId, cancellationToken);

    // Kısmi güncelleme: sadece gövdede olan alanlar değişir. Ham JSON nesnesi alınır, çünkü "gönderilmedi" ile
    // "null (temizle)" ayrımı DTO'da kaybolur. Gövdedeki id/email gibi alanlar doğrulayıcıda reddedilir
    [HttpPatch("me")]
    public async Task<ActionResult<UserProfile>> UpdateMe([FromBody] JsonElement body, CancellationToken cancellationToken)
    {
        var update = profilePatchParser.Parse(body);
        return await userService.UpdateProfileAsync(currentUser.UserId, update, cancellationToken);
    }
}
