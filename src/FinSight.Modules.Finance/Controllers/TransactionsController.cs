using System.Text.Json;
using FinSight.Modules.Finance.Dtos;
using FinSight.Modules.Finance.Services;
using FinSight.SharedKernel.Security;
using Microsoft.AspNetCore.Mvc;

namespace FinSight.Modules.Finance.Controllers;

[ApiController]
[Route("api/transactions")]
public sealed class TransactionsController(ITransactionService transactionService, TransactionRequestParser parser, ICurrentUser currentUser) : ControllerBase
{
    [AcceptVerbs("GET", "HEAD", Route = "")]
    public async Task<ActionResult<TransactionPage>> List(
        [FromQuery] string? from,
        [FromQuery] string? to,
        [FromQuery] string? type,
        [FromQuery] string? categoryId,
        [FromQuery] string? q,
        [FromQuery] string? page,
        [FromQuery] string? pageSize,
        [FromQuery] string? cardId,
        CancellationToken cancellationToken)
        => await transactionService.ListAsync(currentUser.UserId, parser.ParseListQuery(from, to, type, categoryId, q, page, pageSize, cardId), cancellationToken);

    [AcceptVerbs("GET", "HEAD", Route = "summary")]
    public async Task<ActionResult<MonthlySummary>> Summary([FromQuery] string? month, CancellationToken cancellationToken)
    {
        var parsed = parser.ParseSummaryMonth(month);
        return await transactionService.GetMonthlySummaryAsync(currentUser.UserId, parsed.Year, parsed.Month, cancellationToken);
    }

    [AcceptVerbs("GET", "HEAD", Route = "{id:long}")]
    public async Task<ActionResult<TransactionResponse>> Get(long id, CancellationToken cancellationToken)
        => await transactionService.GetAsync(currentUser.UserId, id, cancellationToken);

    [HttpPost]
    public async Task<ActionResult<TransactionResponse>> Create([FromBody] JsonElement body, CancellationToken cancellationToken)
    {
        var created = await transactionService.CreateAsync(currentUser.UserId, parser.ParseCreate(body), cancellationToken);
        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    [HttpPatch("{id:long}")]
    public async Task<ActionResult<TransactionResponse>> Update(long id, [FromBody] JsonElement body, CancellationToken cancellationToken)
        => await transactionService.UpdateAsync(currentUser.UserId, id, parser.ParseUpdate(body), cancellationToken);

    [HttpDelete("{id:long}")]
    public async Task<IActionResult> Delete(long id, CancellationToken cancellationToken)
    {
        await transactionService.DeleteAsync(currentUser.UserId, id, cancellationToken);
        return NoContent();
    }
}
