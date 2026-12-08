using System.Text.Json;
using System.Text.Json.Nodes;

namespace CryptoDash.Application.Trading;

public record OfficeSpecialty(string Mandate, string Boundary, string[] Consults, string[] Sources);
public record OfficeNewsItem(string Id, string SourceId, string Title, string Url, long PublishedAt, long FetchedAt, long ExpiresAt, string Excerpt = "", string Kind = "Official", string[]? Topics = null);
public record OfficeNewsSource(string Id, string Name, string Url, string State, long? CheckedAt, long? SucceededAt, int AvailableItems, string Kind = "Official");
public record OfficeKnowledgeSnapshot(bool Enabled, long ObservedAt, int PollSeconds, int FreshnessSeconds,
    IReadOnlyList<OfficeNewsSource> Sources, IReadOnlyList<OfficeNewsItem> Items)
{
    public static OfficeKnowledgeSnapshot Empty(long now) => new(false, now, 120, 600, [], []);
}
public interface IOfficeKnowledge
{
    Task<OfficeKnowledgeSnapshot> GetAsync(CancellationToken ct);
    Task RefreshAsync(CancellationToken ct);
}
public sealed class OfficeKnowledgeOptions { public bool Enabled { get; set; } }

public static class OfficeSpecialists
{
    public const string Version = "specialists-v2";
    public const int MaxConsultations = 2;
    public static readonly (string Agent, string Recipient)[] Steps = [
        ("orion", "equipe"), ("macro", "orion"), ("nomos", "orion"), ("bit", "orion"), ("relay", "orion"),
        ("nova", "orion"), ("lyra", "orion"), ("aegis", "orion"), ("orion", "bolt")];
    private static readonly string[] AllSources = ["fed", "sec", "bitcoin-core", "coinbase-status"];
    public static readonly IReadOnlyDictionary<string, OfficeSpecialty> Profiles = new Dictionary<string, OfficeSpecialty> {
        ["atlas"] = new("Validar origem, continuidade e horário dos candles.", "Dados do feed; não interpreta notícias nem escolhe operações.", [], []),
        ["sigma"] = new("Conferir walk-forward, sensibilidade e bootstrap publicados.", "Não altera critérios nem promove estratégias reprovadas.", [], []),
        ["orion"] = new("Coordenar pareceres, explicitar dúvidas e encaminhar questões ao especialista competente.", "Síntese consultiva; não libera capital, altera regras ou cria ordens.", ["macro", "nomos", "bit", "relay", "nova", "lyra", "aegis"], AllSources),
        ["iris"] = new("Medir atraso, lacunas e qualidade do mercado público selecionado.", "Saúde de dados não é previsão de preços.", [], []),
        ["macro"] = new("Acompanhar comunicados oficiais do Federal Reserve e propor verificações de contexto macroeconômico.", "Cobertura dos comunicados do Fed; sem calendário completo ou previsão de juros.", ["nomos", "aegis"], ["fed"]),
        ["nomos"] = new("Acompanhar comunicados da SEC e distinguir hipótese de risco regulatório de regra confirmada.", "Cobertura da SEC; não é parecer jurídico nem cobertura mundial.", ["macro", "bit", "aegis"], ["sec"]),
        ["bit"] = new("Acompanhar publicações do Bitcoin Core e levantar dúvidas sobre protocolo e segurança.", "Comunicados do projeto; não há análise on-chain, leitura integral do código ou auditoria de segurança.", ["relay", "aegis"], ["bitcoin-core"]),
        ["relay"] = new("Acompanhar incidentes publicados pela Coinbase e separar infraestrutura externa da saúde do feed Binance.", "Status Coinbase não prova disponibilidade da Binance nem liquidez de mercado.", ["bit", "aegis"], ["coinbase-status"]),
        ["vault"] = new("Conferir caixa e reservas da carteira selecionada.", "Tesouraria virtual; não movimenta dinheiro real.", [], []),
        ["echo"] = new("Reproduzir eventos históricos do snapshot.", "Replay não é evidência de execução em produção.", [], []),
        ["vera"] = new("Conciliar caixa, posições, reservas e fills registrados.", "Auditoria determinística; conversa não corrige o razão.", [], []),
        ["bolt"] = new("Exibir execuções virtuais do motor e a trilha de ordens.", "Não aceita ordens de agentes de IA.", [], []),
        ["aegis"] = new("Revisar exposição, limites, conciliação e incertezas dos pareceres.", "Não relaxa limites, não remove proteção e não promove pesquisa.", ["macro", "nomos", "bit", "relay", "nova", "lyra"], AllSources),
        ["nova"] = new("Interpretar exclusivamente a regra de tendência e seus parâmetros imutáveis.", "Estratégia independente; notícias não mudam sinal, parâmetros ou execução.", ["macro", "nomos", "bit", "relay", "aegis"], AllSources),
        ["lyra"] = new("Interpretar exclusivamente a regra de reversão à média e seus parâmetros imutáveis.", "Estratégia independente; não exige consenso com tendência.", ["macro", "nomos", "bit", "relay", "aegis"], AllSources),
        ["pulse"] = new("Monitorar recuperação e persistência do paper trading.", "Paper usa saldo virtual e não comprova lucro futuro.", [], []),
        ["vega"] = new("Exibir controles e evidência da sessão Binance Spot Testnet.", "Sem credenciais, não afirma teste autenticado; não acessa produção.", [], []),
        ["athena"] = new("Controlar mandato, validação das falas e teto global de API.", "Não aumenta orçamento nem autoriza dinheiro real.", [], [])
    };
    public static string Question(string target) => target switch {
        "macro" => "Como devo considerar o contexto macroeconômico disponível antes do meu parecer?",
        "nomos" => "Que verificação regulatória devo solicitar antes do meu parecer?",
        "bit" => "Que verificação sobre protocolo Bitcoin devo solicitar antes do meu parecer?",
        "relay" => "Que distinções de infraestrutura devo preservar antes do meu parecer?",
        "nova" => "Como devo respeitar a regra de tendência independente neste parecer?",
        "lyra" => "Como devo respeitar a regra de reversão independente neste parecer?",
        "aegis" => "Que controles de risco devo revisar antes do meu parecer?",
        _ => ""
    };
    public static OfficeSpecialty Profile(string agent, bool paperExperiment, bool expandedNews = false, bool technicalAvailable = false) {
        var profile = Profiles[agent];
        if (expandedNews) profile = OfficeCryptoNews.ExpandProfile(agent, profile);
        if (!paperExperiment) return profile;
        if (technicalAvailable) return agent switch {
            "nova" => profile with { Mandate = "Interpretar SMA rápida/lenta, relação e cruzamento calculados no período indicado pelo snapshot de BTCBRL, junto às notícias e à memória.", Boundary = "Use somente médias calculadas com dados válidos e indique quais utilizou. Diferencie a relação atual de um cruzamento recente. Sua análise não promove a estratégia clássica nem cria ordens." },
            "lyra" => profile with { Mandate = "Interpretar a posição do fechamento nas bandas percentuais em torno da SMA lenta e a distância da média, junto às notícias e à memória.", Boundary = "Use somente bandas calculadas com dados válidos e indique quais utilizou. São bandas percentuais em torno da média. A posição do fechamento não comprova reversão nem autoriza uma ordem." },
            "orion" => profile with { Boundary = "Pode propor HOLD/BUY/SELL no mandato paper, combinando notícias, memória própria e evidência técnica disponível; revisão Aegis e limites permanecem no motor." },
            _ => profile
        };
        return agent switch {
            "nova" => profile with { Mandate = "Questionar, de forma condicional, se as notícias e lições históricas sustentam uma hipótese de persistência ou tendência para BTC.",
                Boundary = "Neste mandato experimental não há indicadores SMA calculados. Não afirme cruzamentos, ausência de sinal ou estado atual de uma regra clássica; explicite a lacuna e a hipótese." },
            "lyra" => profile with { Mandate = "Questionar, de forma condicional, se as notícias e lições históricas sustentam uma hipótese contrária ou de reversão para BTC.",
                Boundary = "Neste mandato experimental não há banda de reversão calculada. Não afirme posição do preço, banda acionada ou sinal atual de uma regra clássica; explicite a lacuna e a hipótese." },
            "orion" => profile with { Boundary = "Pode propor HOLD/BUY/SELL apenas para o mandato paper experimental. Notícias e memória exigem vínculos explícitos; risco, tamanho e execução permanecem no motor. Não altera parâmetros nem opera dinheiro real." },
            _ => profile
        };
    }
    public static bool CanConsult(string caller, string target) => Profiles.TryGetValue(caller, out var p) && p.Consults.Contains(target) && Question(target) != "";
    public static bool IsNew(string context) => JsonNode.Parse(context)?["teamProtocol"]?.GetValue<string>() == Version;
    public static bool LegacyUnverified(string context) => JsonNode.Parse(context)?["teamProtocol"]?.GetValue<string>() == "specialists-v1";
    public static readonly IReadOnlyDictionary<string, string> Recommendations = new Dictionary<string, string> {
        ["ObserveStrategy"] = "Sugiro manter a estratégia em observação e consultar evidência adicional antes de reavaliar.",
        ["ReviewResearch"] = "Recomendo revisar a evidência da pesquisa antes de reavaliar a estratégia.",
        ["CheckMacro"] = "Sugiro consultar o especialista de macroeconomia e verificar a relevância das fontes para esta carteira.",
        ["CheckRegulation"] = "Sugiro consultar o especialista de regulação e verificar o escopo dos comunicados antes de formar uma hipótese.",
        ["CheckProtocol"] = "Recomendo revisar publicações do protocolo com o especialista e explicitar eventuais lacunas de cobertura.",
        ["CheckInfrastructure"] = "Sugiro conferir a infraestrutura de cada fornecedor separadamente e verificar a saúde do feed selecionado.",
        ["ReviewLimits"] = "Recomendo conferir os limites da carteira e os controles agregados da conta antes de reavaliar.",
        ["ReviewReconciliation"] = "Sugiro conferir o razão, as reservas e as posições antes de reavaliar a carteira.",
        ["WaitForData"] = "Sugiro aguardar dados válidos e conferir a saúde do feed antes de reavaliar a carteira.",
        ["SeparateStrategies"] = "Recomendo avaliar cada estratégia de forma independente e preservar seus próprios parâmetros e limites.",
        ["InsufficientEvidence"] = "Considero necessário buscar evidência adicional e explicitar a incerteza antes de concluir uma avaliação."
    };
    public static string[] RecommendationCodes(string agent, string context)
    {
        var reasons = OfficeAgentTextPolicy.Reasons(context); var codes = new List<string> { "InsufficientEvidence" };
        if (reasons.Contains("ResearchRejected")) codes.Add("ReviewResearch");
        switch (agent) {
            case "macro": codes.Add("CheckMacro"); break;
            case "nomos": codes.Add("CheckRegulation"); break;
            case "bit": codes.Add("CheckProtocol"); break;
            case "relay": codes.Add("CheckInfrastructure"); break;
            case "aegis": codes.AddRange(["ReviewLimits", "ReviewReconciliation", "SeparateStrategies"]); break;
            case "nova": case "lyra": codes.AddRange(["ObserveStrategy", "SeparateStrategies"]); break;
            case "orion": codes.AddRange(Recommendations.Keys.Where(x => x != "ReviewResearch" && x != "WaitForData" && x != "InsufficientEvidence")); break;
        }
        if (reasons.Contains("DataUnavailable")) codes.Add("WaitForData");
        return codes.Distinct().ToArray();
    }
    public static bool ValidRecommendation(string agent, string text, string context) =>
        RecommendationCodes(agent, context).Any(code => Recommendations[code] == text);
    public static string ForCall(string context, string agent, bool allowConsultation, long now, IEnumerable<string>? consulted = null)
    {
        var root = JsonNode.Parse(context)!.AsObject();
        var expanded = root["newsProtocol"]?.GetValue<string>() == OfficeCryptoNews.Version;
        var technical = OfficeTechnicals.Read(context);
        var p = Profile(agent, AiPaperDecisionPolicy.Enabled(context), expanded, technical?.State == "Ready");
        if (technical is not null) { root["technical"] = JsonSerializer.SerializeToNode(OfficeTechnicals.Scope(technical, agent)); root["technicalRole"] = agent; }
        root["specialty"] = JsonSerializer.SerializeToNode(p);
        root["consultationTargets"] = JsonSerializer.SerializeToNode(allowConsultation ? p.Consults.Except(consulted ?? []).Where(target => ParallelPaperPolicy.AllowsConsultation(context, target)).ToArray() : []);
        root["callObservedAt"] = now;
        if (root["knowledge"] is JsonObject knowledge && knowledge["Items"] is JsonArray items) {
            if (expanded) knowledge["Items"] = JsonSerializer.SerializeToNode(OfficeCryptoNews.Select(items.Deserialize<OfficeNewsItem[]>() ?? [], now, agent, p.Sources));
            else knowledge["Items"] = new JsonArray(items.Where(x => x is not null &&
                p.Sources.Contains(x["SourceId"]!.GetValue<string>()) && x["ExpiresAt"]!.GetValue<long>() > now && x["FetchedAt"]!.GetValue<long>() + 600000 >= now)
                .GroupBy(x => x!["SourceId"]!.GetValue<string>()).SelectMany(g => g.Take(2)).Select(x => x!.DeepClone()).ToArray());
        }
        return root.ToJsonString();
    }
    public static string[] EvidenceIds(string context) {
        using var doc = JsonDocument.Parse(context);
        return doc.RootElement.TryGetProperty("knowledge", out var k) && k.TryGetProperty("Items", out var items)
            ? items.EnumerateArray().Select(x => x.GetProperty("Id").GetString()!).ToArray() : [];
    }
    public static bool ValidEvidence(OfficeAgentCompletion result, string context) =>
        (result.EvidenceIds ?? []).Length <= 8 && (result.EvidenceIds ?? []).Distinct().Count() == (result.EvidenceIds ?? []).Length &&
        (result.EvidenceIds ?? []).All(EvidenceIds(context).Contains);
}
