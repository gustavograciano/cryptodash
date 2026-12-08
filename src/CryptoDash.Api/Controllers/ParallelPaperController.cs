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
    [HttpPost] public async Task<IActionResult> Start(CancellationToken ct) {
        try { return Ok(await service.StartAsync(UserId, ct)); }
        catch (KeyNotFoundException) { return NotFound(); }
        catch (TradingValidationException e) { return UnprocessableEntity(new { error = e.Message }); }
        catch (TradingConflictException e) { return Conflict(new { error = e.Message }); }
    }
}
