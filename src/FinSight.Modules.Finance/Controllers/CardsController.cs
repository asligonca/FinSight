using System.Text.Json;
using FinSight.Modules.Finance.Dtos;
using FinSight.Modules.Finance.Services;
using FinSight.SharedKernel.Security;
using Microsoft.AspNetCore.Mvc;

namespace FinSight.Modules.Finance.Controllers;

[ApiController]
[Route("api/cards")]
public sealed class CardsController(ICardService cardService, CardRequestParser parser, ICurrentUser currentUser) : ControllerBase
{
    [AcceptVerbs("GET", "HEAD", Route = "")]
    public async Task<ActionResult<IReadOnlyList<CardResponse>>> List(CancellationToken cancellationToken)
        => Ok(await cardService.ListAsync(currentUser.UserId, cancellationToken));

    [AcceptVerbs("GET", "HEAD", Route = "{id:long}")]
    public async Task<ActionResult<CardResponse>> Get(long id, CancellationToken cancellationToken)
        => await cardService.GetAsync(currentUser.UserId, id, cancellationToken);

    [HttpPost]
    public async Task<ActionResult<CardResponse>> Create([FromBody] JsonElement body, CancellationToken cancellationToken)
    {
        var created = await cardService.CreateAsync(currentUser.UserId, parser.ParseCreate(body), cancellationToken);
        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    [HttpPatch("{id:long}")]
    public async Task<ActionResult<CardResponse>> Update(long id, [FromBody] JsonElement body, CancellationToken cancellationToken)
        => await cardService.UpdateAsync(currentUser.UserId, id, parser.ParseUpdate(body), cancellationToken);
}
