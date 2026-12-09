using System.Security.Claims;
using CryptoDash.Application.Trading;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CryptoDash.Api.Controllers;

[ApiController, Authorize, Route("api/v1/trading/ai-paper")]
public sealed class AiPaperController(AiPaperService service) : ControllerBase
{
    private int UserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    [HttpGet] public async Task<IActionResult> Current(CancellationToken ct) => Ok(await service.CurrentAsync(UserId, ct));
    [HttpPost] public IActionResult Start(CreateAiPaperRequest request) => Retired();
    [HttpGet("{walletId:guid}")] public async Task<IActionResult> Get(Guid walletId, CancellationToken ct) {
        try { return Ok(await service.GetAsync(UserId, walletId, ct)); } catch (KeyNotFoundException) { return NotFound(); }
    }
    [HttpPost("{walletId:guid}/complete-24h")] public IActionResult Complete24Hours(Guid walletId) => Retired();
    [HttpPost("{walletId:guid}/extend-frozen-7d")] public IActionResult ExtendFrozen(Guid walletId) => Retired();
    private IActionResult Retired() => StatusCode(410,new { error="Experimentos IA legados somente para consulta. Novas ativações e extensões encerradas." });
    [HttpGet("{walletId:guid}/decisions/{runId:guid}")] public async Task<IActionResult> Explanation(Guid walletId, Guid runId, CancellationToken ct) {
        try { return Ok(await service.ExplainAsync(UserId, walletId, runId, ct)); } catch (KeyNotFoundException) { return NotFound(); }
    }
}
