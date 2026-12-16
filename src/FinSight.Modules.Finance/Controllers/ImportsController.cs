using System.Text.Json;
using FinSight.Modules.Finance.Dtos;
using FinSight.Modules.Finance.Services;
using FinSight.SharedKernel.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace FinSight.Modules.Finance.Controllers;

[ApiController]
[Route("api/transactions/imports")]
public sealed class ImportsController(ITransactionImportService importService, ImportRequestParser parser, ICurrentUser currentUser) : ControllerBase
{
    [HttpPost("preview")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(FinanceLimits.ImportMaxRequestBytes)]
    public async Task<ActionResult<ImportPreview>> Preview(IFormFile? file, [FromForm] string? cardId, CancellationToken cancellationToken)
    {
        var card = parser.ParsePreviewCardId(cardId);
        var content = await ReadAsync(file, cancellationToken);
        return await importService.PreviewAsync(currentUser.UserId, file?.FileName ?? string.Empty, content, cancellationToken, card);
    }

    [HttpPost]
    public async Task<ActionResult<ImportResult>> Import([FromBody] JsonElement body, CancellationToken cancellationToken)
    {
        var result = await importService.ImportAsync(currentUser.UserId, parser.ParseImport(body), cancellationToken);
        return result.ImportId is null ? Ok(result) : StatusCode(StatusCodes.Status201Created, result);
    }

    [AcceptVerbs("GET", "HEAD", Route = "")]
    public async Task<ActionResult<IReadOnlyList<ImportSummary>>> List(CancellationToken cancellationToken)
        => Ok(await importService.ListAsync(currentUser.UserId, cancellationToken));

    [HttpDelete("{id:long}")]
    public async Task<IActionResult> Delete(long id, CancellationToken cancellationToken)
    {
        await importService.DeleteAsync(currentUser.UserId, id, cancellationToken);
        return NoContent();
    }

    private static async Task<byte[]> ReadAsync(IFormFile? file, CancellationToken cancellationToken)
    {
        if (file is null || file.Length == 0)
        {
            return [];
        }
        var length = (int)Math.Min(file.Length, FinanceLimits.ImportMaxDocumentBytes + 1L);
        var buffer = new byte[length];
        await using var stream = file.OpenReadStream();
        await stream.ReadExactlyAsync(buffer, cancellationToken);
        return buffer;
    }
}
