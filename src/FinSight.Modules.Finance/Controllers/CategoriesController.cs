using System.Text.Json;
using FinSight.Modules.Finance.Dtos;
using FinSight.Modules.Finance.Services;
using FinSight.SharedKernel.Security;
using Microsoft.AspNetCore.Mvc;

namespace FinSight.Modules.Finance.Controllers;

[ApiController]
[Route("api/categories")]
public sealed class CategoriesController(ICategoryService categoryService, CategoryRequestParser parser, ICurrentUser currentUser) : ControllerBase
{
    [AcceptVerbs("GET", "HEAD", Route = "")]
    public async Task<ActionResult<IReadOnlyList<CategoryResponse>>> List(
        [FromQuery] string? type, [FromQuery] string? includeArchived, CancellationToken cancellationToken)
        => Ok(await categoryService.ListAsync(currentUser.UserId, parser.ParseListQuery(type, includeArchived), cancellationToken));

    [AcceptVerbs("GET", "HEAD", Route = "{id:long}")]
    public async Task<ActionResult<CategoryResponse>> Get(long id, CancellationToken cancellationToken)
        => await categoryService.GetAsync(currentUser.UserId, id, cancellationToken);

    [HttpPost]
    public async Task<ActionResult<CategoryResponse>> Create([FromBody] JsonElement body, CancellationToken cancellationToken)
    {
        var created = await categoryService.CreateAsync(currentUser.UserId, parser.ParseCreate(body), cancellationToken);
        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    [HttpPatch("{id:long}")]
    public async Task<ActionResult<CategoryResponse>> Update(long id, [FromBody] JsonElement body, CancellationToken cancellationToken)
        => await categoryService.UpdateAsync(currentUser.UserId, id, parser.ParseUpdate(body), cancellationToken);

    [HttpPost("{id:long}/archive")]
    public async Task<IActionResult> Archive(long id, CancellationToken cancellationToken)
    {
        await categoryService.ArchiveAsync(currentUser.UserId, id, cancellationToken);
        return NoContent();
    }

    [HttpPost("{id:long}/unarchive")]
    public async Task<IActionResult> Unarchive(long id, CancellationToken cancellationToken)
    {
        await categoryService.UnarchiveAsync(currentUser.UserId, id, cancellationToken);
        return NoContent();
    }

    [HttpDelete("{id:long}")]
    public async Task<IActionResult> Delete(long id, CancellationToken cancellationToken)
    {
        await categoryService.DeleteAsync(currentUser.UserId, id, cancellationToken);
        return NoContent();
    }
}
