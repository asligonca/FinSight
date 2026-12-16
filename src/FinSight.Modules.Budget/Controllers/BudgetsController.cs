using System.Text.Json;
using FinSight.Modules.Budget.Dtos;
using FinSight.Modules.Budget.Services;
using FinSight.SharedKernel.Security;
using Microsoft.AspNetCore.Mvc;

namespace FinSight.Modules.Budget.Controllers;

[ApiController]
[Route("api/budgets")]
public sealed class BudgetsController(
    IBudgetService budgetService,
    IForecastService forecastService,
    BudgetRequestParser parser,
    ICurrentUser currentUser) : ControllerBase
{
    [AcceptVerbs("GET", "HEAD", Route = "")]
    public async Task<ActionResult<BudgetMonth>> Month([FromQuery] string? month, CancellationToken cancellationToken)
        => await budgetService.GetMonthAsync(currentUser.UserId, parser.ParseMonth(month), cancellationToken);

    [AcceptVerbs("GET", "HEAD", Route = "forecast")]
    public async Task<ActionResult<BudgetForecast>> Forecast([FromQuery] string? month, CancellationToken cancellationToken)
        => await forecastService.GetForecastAsync(currentUser.UserId, parser.ParseMonth(month), cancellationToken);

    [AcceptVerbs("GET", "HEAD", Route = "{id:long}")]
    public async Task<ActionResult<BudgetItem>> Get(long id, CancellationToken cancellationToken)
        => await budgetService.GetAsync(currentUser.UserId, id, cancellationToken);

    [HttpPost]
    public async Task<ActionResult<BudgetItem>> Create([FromBody] JsonElement body, CancellationToken cancellationToken)
    {
        var created = await budgetService.CreateAsync(currentUser.UserId, parser.ParseCreate(body), cancellationToken);
        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    [HttpPost("copy")]
    public async Task<ActionResult<BudgetCopyResult>> Copy([FromBody] JsonElement body, CancellationToken cancellationToken)
        => await budgetService.CopyAsync(currentUser.UserId, parser.ParseCopy(body), cancellationToken);

    [HttpPatch("{id:long}")]
    public async Task<ActionResult<BudgetItem>> Update(long id, [FromBody] JsonElement body, CancellationToken cancellationToken)
        => await budgetService.ChangeAmountAsync(currentUser.UserId, id, parser.ParseAmountChange(body), cancellationToken);

    [HttpDelete("{id:long}")]
    public async Task<IActionResult> Delete(long id, CancellationToken cancellationToken)
    {
        await budgetService.DeleteAsync(currentUser.UserId, id, cancellationToken);
        return NoContent();
    }
}
