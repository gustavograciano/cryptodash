using System.Security.Claims;
using CryptoDash.Application.Trading;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CryptoDash.Api.Controllers;

[ApiController, Authorize, Route("api/v1/trading/parallel-paper")]
public sealed class ParallelPaperController(ParallelPaperService service) : ControllerBase
{
    private int UserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    [HttpGet] public async Task<IActionResult> Current(CancellationToken ct) {
        try { return Ok(await service.CurrentAsync(UserId, ct)); } catch (KeyNotFoundException) { return NotFound(); }
    }
    [HttpPost] public IActionResult Start() => StatusCode(410,new { error="Novos experimentos intradiários desativados. Os experimentos congelados antigos terminam em 15/12 sem extensão." });
}
