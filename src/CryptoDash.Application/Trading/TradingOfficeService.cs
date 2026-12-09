namespace CryptoDash.Application.Trading;

public record OfficeFloor(int Number, string Name, string Function, string State, string Summary, string Detail,
    string Mode, string Route, string ActionLabel);
public record OfficeTrail(string Stage, string State, string Evidence, long? Time);
public record OfficeSnapshot(DateTimeOffset ObservedAt, bool RealMoneyEnabled, int GenerativeAiCalls,
    Guid? SelectedWalletId, IReadOnlyList<TradingSummaryDto> Wallets, IReadOnlyList<OfficeFloor> Floors,
    Guid? CorrelationId, IReadOnlyList<OfficeTrail> Trail, string ResearchProtocol, string ResearchSha256);

public sealed class TradingOfficeService(TradingService trading, SpotTestnetService testnet, IResearchStudy research, OfficeAgentService? agents = null)
{
    public async Task<OfficeSnapshot> GetAsync(int userId, Guid? walletId, CancellationToken ct)
    {
        var wallets = await trading.ListAsync(userId, ct);
        var selected = walletId is { } id ? wallets.SingleOrDefault(w => w.WalletId == id) ?? throw new KeyNotFoundException()
            : wallets.FirstOrDefault(w => w.Environment == "Paper") ?? wallets.FirstOrDefault();
        var detail = selected is null ? null : await trading.GetAsync(userId, selected.WalletId, ct);
        SpotTestnetStatus? external;
        try { external = await testnet.StatusAsync(userId, ct); } catch (KeyNotFoundException) { external = null; }
        var report = research.Report;
        var crew = agents is null ? null : await agents.GetAsync(userId, selected?.WalletId, ct);
        var evaluated = report.Strategies.Count;
        var candidates = report.Strategies.Count(s => s.Verdict == "FurtherValidationOnly");
        var paperCount = wallets.Count(w => w.Environment == "Paper");
        var replayCount = wallets.Count(w => w.Environment == "Replay");
        var suffix = selected is null ? "" : $"?wallet={selected.WalletId}";
        var riskState = detail is null ? "Empty" : !detail.Reconciled ? "Conflict" : selected!.Paused ? "Paused" : detail.Paper is { State: not "Ready" } ? "Waiting" : "Ready";
        var d = detail?.Decisions.LastOrDefault(x => x.Orders.Count > 0) ?? detail?.Decisions.LastOrDefault();
        var orders = d?.Orders ?? Array.Empty<OrderDto>(); var fills = orders.SelectMany(o => o.Fills).ToList();
        var trail = d is null ? new List<OfficeTrail>() : new List<OfficeTrail> {
            new("Dados", "Recorded", $"{detail!.Dataset.Exchange}; {detail.Dataset.Symbol}; candle fechado em UTC.", d.CloseTime),
            new("Regra / analista", "Recorded", d.Reason, d.CloseTime),
            new("Gestão de risco", d.RiskAllowed ? "Allowed" : d.Signal == "AGUARDAR" ? "Waiting" : "Blocked", d.RiskReason, d.CloseTime),
            new("Execução", orders.Count == 0 ? "Waiting" : orders.Any(o => o.Status == "Pending") ? "Pending" : "Recorded", orders.Count == 0 ? "Nenhuma ordem criada por esta decisão." : string.Join("; ", orders.Select(o => $"{o.Side}: {o.Status}")), fills.Count == 0 ? null : fills.Max(f => f.Time)),
            new("Auditoria", detail.Reconciled ? "Ready" : "Conflict", detail.ReconciliationReason, null) };
        var floors = new List<OfficeFloor>();
        void Floor(int number, string name, string function, string state, string summary, string description, string route, string action, string mode = "Código determinístico")
            => floors.Add(new(number, name, function, state, summary, description, mode, route, action));
        Floor(16, "Terraço", "Visão do escritório", "Available", $"{wallets.Count} carteiras virtuais", "O prédio acompanha dados da sua sessão e pesquisa publicada. Salas ilustradas representam funções; não são prova de agentes de IA executando operações.", "/trading", "Abrir mesa");
        Floor(15, "Diretoria", "Mandato e ambientes", "Locked", "Dinheiro real bloqueado", "Nenhum resultado de pesquisa libera capital real. As estratégias paper e as ordens explícitas Testnet continuam em ambientes separados.", "/trading/testnet", "Consultar ambientes");
        Floor(14, "Binance Testnet", "Conexão externa de teste", external?.State ?? "Unavailable", external is null ? "Sem sessão autorizada" : external.CredentialsPresent ? external.Reason : "Credenciais de teste ausentes", external?.ProtectionState ?? "Nenhum acesso à conta de outro usuário é exibido. Nenhuma integração adicional é simulada.", "/trading/testnet", "Abrir Spot Testnet", "Adaptador Testnet");
        Floor(13, "Binance Paper", "Mercado público e saldo virtual", detail?.Paper?.State ?? (paperCount == 0 ? "Empty" : "Available"),
            detail?.Paper?.Reason ?? $"{paperCount} carteiras paper cadastradas", detail?.Paper is { } feed ? $"Último evento: {(feed.LastEventTime is { } time ? DateTimeOffset.FromUnixTimeMilliseconds(time).ToString("dd/MM/yyyy HH:mm:ss 'UTC'") : "ainda ausente")}; idade calculada pela API: {feed.EventAgeSeconds:F1} s. Reconexões: {feed.Reconnections}." : "Selecione uma carteira Paper para consultar o atraso real e a saúde do feed.", selected?.StrategyVersion == AiPaperPolicy.Version ? "/trading/ai-paper" : "/trading" + suffix, "Abrir paper");
        foreach (var (number, strategy, name) in new[] { (12, "trend-sma-v1", "Tendência"), (11, "mean-reversion-v1", "Reversão à média") })
        {
            var matching = wallets.Where(w => w.StrategyVersion == strategy).ToList();
            var w = matching.FirstOrDefault();
            var result = report.Strategies.Single(s => s.StrategyVersion == strategy);
            var verdict = result.Verdict == "Rejected" ? "reprovada" : result.Verdict == "Inconclusive" ? "inconclusiva" : "candidata a validação adicional";
            Floor(number, name, strategy, result.Verdict, $"{matching.Count} carteiras; pesquisa {verdict}", w is null ? "Ainda não há carteira desta regra na sua sessão. A avaliação publicada usa dados históricos, sem operar sua conta." : "Cada robô de carteira apresenta seus parâmetros e resultado. Os analistas de IA são compartilhados; o motor aplica os limites persistidos e a pesquisa não promove regras para execução externa.", w is null ? "/trading/research" : $"/trading?wallet={w.WalletId}", w is null ? "Examinar pesquisa" : "Abrir estratégia");
        }
        Floor(10, "Gestão de risco", "Limites e pausa", riskState, selected?.Paused == true ? "Entradas pausadas" : detail?.ReconciliationReason ?? "Selecione uma carteira", detail?.ProtectionState ?? "Sem posição gerida selecionada. A pausa autenticada é controlada na mesa e persistida no servidor.", "/trading" + suffix, "Abrir riscos e pausa");
        Floor(9, "Execução", "Intenções e preenchimentos", orders.Any(o => o.Status == "Pending") ? "Pending" : fills.Count > 0 ? "Recorded" : "Waiting", $"{orders.Count} ordens na decisão selecionada", d is null ? "Sem decisão registrada nesta carteira." : $"Sinal {d.Signal}; {fills.Count} execuções. Correlação {d.CorrelationId}. Execução somente no ambiente indicado na mesa.", "/trading" + suffix, "Inspecionar operação");
        Floor(8, "Auditoria", "Conciliação e evidência", detail is null ? "Empty" : detail.Reconciled ? "Ready" : "Conflict", detail?.Reconciled == true ? "Razão conferido" : "Conciliação pendente", detail?.ReconciliationReason ?? "Cadastre uma carteira para acompanhar ordens, comissões e efeito no saldo.", "/trading/performance" + suffix, "Conferir lançamentos");
        Floor(7, "Sala de replay", "Reprodução histórica", replayCount > 0 ? "Available" : "Empty", $"{replayCount} carteiras de replay", "O cenário de janeiro de 2024 continua disponível para rastrear sinais e reproduzir o mesmo livro. Sua pesquisa de robustez está no laboratório separado.", "/trading/lab" + suffix, "Abrir replay");
        Floor(6, "Reserva", "Caixa e exposição", detail is null ? "Empty" : "Recorded", detail is null ? "Nenhuma carteira selecionada" : $"Caixa livre: {detail.FreeCash:G29} {detail.Dataset.QuoteAsset}", detail is null ? "Nenhum saldo é inventado para preencher o prédio." : $"Caixa bloqueado {detail.LockedCash:G29} {detail.Dataset.QuoteAsset}; exposição restante {detail.RemainingExposure:G29} {detail.Dataset.QuoteAsset}. Conta {selected!.Environment}.", "/trading" + suffix, "Consultar saldo");
        Floor(5, "Observatório", "Qualidade, macroeconomia e regulação", detail?.Paper?.State ?? "Waiting", detail?.Paper is null ? "Feed corrente não selecionado" : $"Feed: {detail.Paper.State}", "Íris acompanha o feed. Ceres acompanha comunicados do Fed e Nomos os da SEC, com data e fonte. Notícias contextualizam pareceres; não mudam as duas regras do motor.", "/trading/office" + suffix, "Conhecer os especialistas");
        Floor(4, "Analistas", "Reuniões e justificativas", crew?.State ?? "Deterministic", crew is null ? "Análise por regras; LLM não conectado" : crew.Reason,
            "Orion coordena especialistas de macro, regulação, protocolo Bitcoin, infraestrutura, tendência, reversão e risco. Dúvidas podem gerar consulta, resposta e continuação registradas. Propostas do mandato paper experimental passam por validação do motor; os pareceres não removem controles.", "/trading/office" + suffix, "Entrar na sala do analista", crew is null ? "Análise determinística; sem LLM" : "Agentes Anthropic e funções do motor");
        Floor(3, "Laboratório", "Walk-forward, sensibilidade e bootstrap", candidates > 0 ? "FurtherValidationOnly" : "Rejected", $"{evaluated} regras avaliadas; {candidates} candidatas", "Estudo versionado, com período final separado, custos adversos e 5.000 trajetórias por bloco. Reprovação ou amostra insuficiente permanecem visíveis.", "/trading/research", "Examinar os três testes", "Pesquisa histórica reproduzível");
        Floor(2, "Central de dados", "Histórico com procedência", "Verified", $"{report.Dataset.Count:N0} candles oficiais", $"BTCUSDT 1h, 2022–2025. SHA-256 {report.Dataset.Sha256}. Uma hora ausente e um fechamento antecipado documentados; nenhum candle foi inventado.", "/trading/research", "Consultar procedência", "Snapshot Binance Vision");
        Floor(1, "Térreo", "Acesso e orientação", "Available", "Bem-vindo ao CriptoDash Quant", "Cada andar abre uma função real do produto. Este é um escritório virtual de pesquisa e operação virtual; corretoras não integradas não aparecem como conectadas.", "/portfolio", "Abrir carteira pessoal");
        return new(DateTimeOffset.UtcNow, false, crew?.Calls ?? 0, selected?.WalletId, wallets, floors, d?.CorrelationId, trail, report.ProtocolVersion, research.ReportSha256);
    }
}
