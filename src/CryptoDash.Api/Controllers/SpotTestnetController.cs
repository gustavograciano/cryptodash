using System.Security.Claims;
using CryptoDash.Application.Trading;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CryptoDash.Api.Controllers;

[ApiController, Authorize, Route("api/v1/trading/testnet")]
[ProducesResponseType(typeof(SpotTestnetStatus), StatusCodes.Status200OK)]
[ProducesResponseType(StatusCodes.Status404NotFound)]
[ProducesResponseType(StatusCodes.Status409Conflict)]
[ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
[ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
public sealed class SpotTestnetController(SpotTestnetService service) : ControllerBase
{
    private int UserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    [HttpGet] public Task<IActionResult> Status(CancellationToken ct) => Run(() => service.StatusAsync(UserId, ct));
    [HttpPost("connect")] public Task<IActionResult> Connect(CancellationToken ct) => Run(() => service.ConnectAsync(UserId, ct));
    [HttpPost("reconcile")] public Task<IActionResult> Reconcile(CancellationToken ct) => Run(() => service.ReconcileAsync(UserId, ct));
    [HttpPost("orders")] public Task<IActionResult> Create(SpotOrderRequest request, CancellationToken ct) => Run(() => service.CreateAsync(UserId, request, ct));
    [HttpPost("orders/{id:guid}/cancel")] public Task<IActionResult> Cancel(Guid id, CancellationToken ct) => Run(() => service.CancelAsync(UserId, id, ct));
    [HttpPost("pause")] public Task<IActionResult> Pause(PauseRequest request, CancellationToken ct) => Run(() => service.PauseAsync(UserId, request.Paused, ct));
    private async Task<IActionResult> Run(Func<Task<SpotTestnetStatus>> action)
    {
        try { return Ok(await action()); }
        catch (KeyNotFoundException) { return NotFound(new { error = "Sessão Testnet não encontrada." }); }
        catch (TradingValidationException ex) { return UnprocessableEntity(new { error = ex.Message }); }
        catch (TradingConflictException ex) { return Conflict(new { error = ex.Message }); }
        catch (SpotExchangeException ex) { return StatusCode(503, new { error = ex.Message, code = ex.Code, uncertain = ex.Uncertain }); }
    }
}
