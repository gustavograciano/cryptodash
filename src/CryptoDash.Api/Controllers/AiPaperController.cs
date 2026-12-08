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
    [HttpPost] public async Task<IActionResult> Start(CreateAiPaperRequest request, CancellationToken ct) {
        try { return Ok(await service.StartAsync(UserId, request, ct)); }
        catch (KeyNotFoundException) { return NotFound(); }
        catch (TradingValidationException e) { return UnprocessableEntity(new { error = e.Message }); }
        catch (TradingConflictException e) { return Conflict(new { error = e.Message }); }
    }
    [HttpGet("{walletId:guid}")] public async Task<IActionResult> Get(Guid walletId, CancellationToken ct) {
        try { return Ok(await service.GetAsync(UserId, walletId, ct)); } catch (KeyNotFoundException) { return NotFound(); }
    }
    [HttpPost("{walletId:guid}/complete-24h")] public async Task<IActionResult> Complete24Hours(Guid walletId, CancellationToken ct) {
        try { return Ok(await service.Complete24HoursAsync(UserId, walletId, ct)); }
        catch (KeyNotFoundException) { return NotFound(); }
        catch (TradingValidationException e) { return UnprocessableEntity(new { error = e.Message }); }
        catch (TradingConflictException e) { return Conflict(new { error = e.Message }); }
    }
    [HttpPost("{walletId:guid}/extend-frozen-7d")]
    public async Task<IActionResult> ExtendFrozen(Guid walletId, CancellationToken ct) {
        try { return Ok(await service.ExtendFrozenAsync(UserId, walletId, ct)); }
        catch (KeyNotFoundException) { return NotFound(); }
        catch (TradingValidationException e) { return UnprocessableEntity(new { error = e.Message }); }
        catch (TradingConflictException e) { return Conflict(new { error = e.Message }); }
    }
    [HttpGet("{walletId:guid}/decisions/{runId:guid}")] public async Task<IActionResult> Explanation(Guid walletId, Guid runId, CancellationToken ct) {
        try { return Ok(await service.ExplainAsync(UserId, walletId, runId, ct)); } catch (KeyNotFoundException) { return NotFound(); }
    }
}
