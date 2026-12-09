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
    [AcceptVerbs("GET", "HEAD", Route = "me")]
    public async Task<ActionResult<UserProfile>> Me(CancellationToken cancellationToken)
        => await userService.GetProfileAsync(currentUser.UserId, cancellationToken);

    [HttpPatch("me")]
    public async Task<ActionResult<UserProfile>> UpdateMe([FromBody] JsonElement body, CancellationToken cancellationToken)
    {
        var update = profilePatchParser.Parse(body);
        return await userService.UpdateProfileAsync(currentUser.UserId, update, cancellationToken);
    }
}
