using System.Globalization;
using CryptoDash.Domain.Entities;

namespace CryptoDash.Application.Trading;

public sealed partial class OfficeAgentService
{
    private IReadOnlyList<OfficeRobot> Robots(IReadOnlyList<TradingSummaryDto> wallets, TradingDetailDto? detail,
        IReadOnlyList<OfficeAgentRun> runs, IReadOnlyList<OfficeAgentCall> calls, string crewState, OfficeAgentRun? active,
        IReadOnlyList<OfficeWalletDesk> desks)
    {
        string N(decimal n) => n.ToString("N2", CultureInfo.GetCultureInfo("pt-BR"));
        var robots = new List<OfficeRobot>();
        var technicalReady = detail?.Summary.StrategyVersion == AiPaperPolicy.Version && OfficeTechnicals.Compute(detail.Dataset, detail.Parameters, detail.ParameterVersion, clock.Now).State == "Ready";
        foreach (var role in Roster) {
            var linked = role.Id is "nova" or "lyra" ? null : detail?.Summary;
            var latest = runs.Where(r => !NeedsReview(r)).SelectMany(Turns).Where(t => t.AgentId == role.Id && t.Source == "Anthropic").MaxBy(t => t.CreatedAt);
            var state = role.Ai ? active?.ActiveAgentId == role.Id ? "Thinking" : active is not null ? "Meeting" : crewState == "Ready" ? "WaitingAnalyst" : crewState : "Observing";
            var task = (latest?.Analysis is { } analysis ? $"Hipótese da IA, não verificada: {analysis.Hypothesis}" : latest?.Text) ?? (role.Ai ? crewState == "Ready" ? "Aguardando o analista convocar uma reunião com evidência da carteira." : "Aguardando configuração e orçamento para conversar pela Anthropic." : "Consultando a evidência registrada desta função.");
            var metricLabel = role.Ai ? "Chamadas hoje" : "Estado"; var metric = calls.Count(c => c.AgentId == role.Id && c.State != "Reserved").ToString(CultureInfo.InvariantCulture);
            var source = "Diário do escritório";
            switch (role.Id) {
                case "atlas": metricLabel = "Candles na fonte"; metric = detail?.Dataset.Candles.Count.ToString(CultureInfo.InvariantCulture) ?? "Sem carteira"; source = detail?.Dataset.Exchange ?? "Nenhuma fonte selecionada"; break;
                case "sigma": metricLabel = "Regras candidatas"; metric = $"{research.Report.Strategies.Count(s => s.Verdict == "FurtherValidationOnly")} / {research.Report.Strategies.Count}"; source = research.Report.ProtocolVersion; task = "Conferindo os pareceres do estudo publicado, sem retreinar nem promover regras."; break;
                case "iris": metricLabel = "Idade do evento"; metric = detail?.Paper?.EventAgeSeconds is { } seconds ? $"{seconds:F1} s" : "Sem feed"; source = "Saúde do feed selecionado"; break;
                case "vault": metricLabel = "Caixa livre virtual"; metric = detail is null ? "Sem carteira" : $"{N(detail.FreeCash)} {detail.Dataset.QuoteAsset}"; source = "Razão da carteira selecionada"; break;
                case "echo": metricLabel = "Eventos em replay"; metric = detail?.Summary.Environment == "Replay" ? detail.Decisions.Count.ToString(CultureInfo.InvariantCulture) : "Selecione replay"; source = "Snapshot histórico"; break;
                case "vera": metricLabel = "Conciliação"; metric = detail is null ? "Sem carteira" : detail.Reconciled ? "Conferido" : "Divergência"; source = "Razão e reservas"; task = detail?.ReconciliationReason ?? "Aguardando uma carteira."; break;
                case "bolt": metricLabel = "Execuções virtuais visíveis"; metric = detail?.Decisions.SelectMany(d => d.Orders).Sum(o => o.Fills.Count).ToString(CultureInfo.InvariantCulture) ?? "Sem carteira"; source = "Fills virtuais validados pelo motor nas decisões carregadas"; task = "Conferindo intenções e fills do motor. Propostas do mandato paper experimental exigem validação; dinheiro real permanece desabilitado."; break;
                case "nova": case "lyra": metricLabel = "Pareceres hoje"; source = "Consultoria compartilhada; resultado financeiro fica no robô de cada carteira"; break;
                case "pulse": metricLabel = "Feed paper"; metric = detail?.Paper?.State ?? "Sem paper"; source = "Worker público Binance"; break;
                case "vega": metricLabel = "Envio real"; metric = "Bloqueado"; source = "Testnet tem sessão separada"; task = "Nenhuma ordem de Testnet é enviada por estes agentes."; break;
                case "athena": metricLabel = "Teto diário IA"; metric = $"US$ {N(options.DailyBudgetUsd)}"; source = "Orçamento UTC do backend"; break;
            }
            robots.Add(new(role.Id, role.Name, role.Role, role.Floor, role.Color, role.Ai ? "Anthropic" : "System", state, task,
                metricLabel, metric, source, linked?.WalletId, calls.Count(c => c.AgentId == role.Id && c.State != "Reserved"),
                calls.Where(c => c.AgentId == role.Id).Sum(c => c.ActualMicros) / 1000000m, Specialty: OfficeSpecialists.Profile(role.Id, detail?.Summary.StrategyVersion == AiPaperPolicy.Version, knowledge is not null, technicalReady)));
        }
        foreach (var desk in desks) {
            var ai = desk.StrategyVersion == AiPaperPolicy.Version;
            var trend = desk.StrategyVersion == "trend-sma-v1";
            var id = $"wallet-{desk.WalletId:N}";
            var name = $"{(ai ? "IA BRL" : trend ? "SMA" : "Reversão")} · {desk.WalletId.ToString("N")[..8]}";
            var color = new[] { "#79b1db", "#b69ad8", "#7bc4aa", "#d5ad73", "#d798ae", "#8abfc8" }[desk.WalletId.ToByteArray()[0] % 6];
            robots.Add(new(id, name, $"{desk.Environment} · {desk.StrategyVersion}", ai ? 13 : trend ? 12 : 11, color, "Strategy", desk.EngineState,
                desk.EngineState == "Paused" ? "Conta pausada; a pausa abrange todas as suas carteiras." :
                    desk.EngineState == "FeedBlocked" ? $"Feed {desk.FeedState}; novas entradas aguardam dados disponíveis e frescos." :
                    desk.EngineState == "RiskBlocked" ? desk.RiskReason : desk.DecisionReason,
                "Resultado da carteira", $"{N(desk.TotalPnl)} {(ai ? "BRL" : "USDT")}", $"Razão {desk.Environment}; realizado e não realizado, líquidos dos custos registrados pelo motor",
                desk.WalletId, 0, 0, desk));
        }
        return robots;
    }
}
