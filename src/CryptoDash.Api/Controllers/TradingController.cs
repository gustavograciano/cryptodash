using System.Security.Claims;
using CryptoDash.Application.Trading;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CryptoDash.Api.Controllers;

[ApiController, Authorize, Route("api/v1/trading")]
public sealed class TradingController(TradingService trading) : ControllerBase
{
    private int UserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    [HttpGet("wallets")]
    public async Task<IActionResult> List(CancellationToken ct) => Ok(await trading.ListAsync(UserId, ct));
    [HttpPost("paper")]
    public Task<IActionResult> CreatePaper(CreatePaperRequest request, CancellationToken ct)
        => Retired();
    [HttpGet("wallets/{id:guid}/observations/{observationId}")]
    public Task<IActionResult> Observation(Guid id, string observationId, CancellationToken ct)
        => Execute(async () => Ok(await trading.ObservationAsync(UserId, id, observationId, ct)));
    [HttpPost("wallets")]
    public Task<IActionResult> Create(CreateTradingWalletRequest request, CancellationToken ct)
        => Retired();
    [HttpGet("wallets/{id:guid}")]
    public Task<IActionResult> Get(Guid id, CancellationToken ct)
        => Execute(async () => Ok(await trading.GetAsync(UserId, id, ct)));
    [HttpPost("wallets/{id:guid}/replay")]
    public Task<IActionResult> Replay(Guid id, ReplayRequest request, CancellationToken ct)
        => Retired();
    [HttpPost("wallets/{id:guid}/repeat")]
    public Task<IActionResult> Repeat(Guid id, CancellationToken ct)
        => Retired();
    [HttpPost("wallets/{id:guid}/pause")]
    public Task<IActionResult> Pause(Guid id, PauseRequest request, CancellationToken ct)
        => Execute(async () => Ok(await trading.PauseAsync(UserId, id, request.Paused, ct)));
    [HttpPost("wallets/{id:guid}/feed-test")]
    public Task<IActionResult> Feed(Guid id, FeedTestRequest request, CancellationToken ct)
        => Execute(async () => Ok(await trading.FeedTestAsync(UserId, id, request.Disconnected, ct)));
    private Task<IActionResult> Retired() => Task.FromResult<IActionResult>(StatusCode(410,new { error="Estratégias intradiárias retiradas da execução. Histórico somente para consulta; candidata TSMOM60 ainda bloqueada." }));
    private async Task<IActionResult> Execute(Func<Task<IActionResult>> action)
    {
        try { return await action(); }
        catch (KeyNotFoundException) { return NotFound(new { error = "Carteira não encontrada." }); }
        catch (TradingValidationException ex) { return UnprocessableEntity(new { error = ex.Message }); }
        catch (TradingConflictException ex) { return Conflict(new { error = ex.Message }); }
    }
}
