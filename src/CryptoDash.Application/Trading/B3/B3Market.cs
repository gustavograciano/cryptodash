using System.Globalization;

namespace CryptoDash.Application.Trading.B3;

// Andar B3: especificações de contrato, calendário de pregão/vencimentos e custos dos minicontratos.
// Somente paper. Nada aqui envia ordem.

/// Especificação de um minicontrato. Custos por lado em day trade, faixa de menor volume da tabela B3 (Tarifação v4.8).
public sealed record B3ContractSpec(string Symbol, string Name, double PointValueBrl, double TickPoints, double FeePerSide, bool FeeInUsd, string ExpiryRule)
{
    public double TickValueBrl => PointValueBrl * TickPoints;
    public double FeePerSideBrl(double usdBrl) => FeeInUsd ? FeePerSide * usdBrl : FeePerSide;
    /// Custo por lado em pontos: emolumentos + slippage em ticks. Corretagem considerada zero.
    public double CostPerSidePoints(double usdBrl, double slippageTicks) => FeePerSideBrl(usdBrl) / PointValueBrl + slippageTicks * TickPoints;
    public double RoundTripBrl(double usdBrl, double slippageTicks) => 2 * CostPerSidePoints(usdBrl, slippageTicks) * PointValueBrl;
}

public static class B3Contracts
{
    public static readonly B3ContractSpec Win = new("WIN", "Mini Ibovespa", 0.20, 5, 0.25, false, "Quarta-feira mais próxima do dia 15 dos meses pares");
    public static readonly B3ContractSpec Wdo = new("WDO", "Mini dólar", 10.0, 0.5, 0.20, true, "Primeiro dia útil do mês de vencimento");
    public static IReadOnlyList<B3ContractSpec> All { get; } = [Win, Wdo];
    public static B3ContractSpec Get(string symbol) => All.FirstOrDefault(c => c.Symbol == symbol) ?? throw new TradingValidationException($"Contrato B3 desconhecido: {symbol}.");
    private const string MonthLetters = "FGHJKMNQUVXZ";

    public static string Code(string symbol, DateOnly expiry) => $"{symbol}{MonthLetters[expiry.Month - 1]}{expiry.Year % 100:00}";

    /// Vencimento do contrato com vencimento no mês/ano informados.
    public static DateOnly Expiry(string symbol, int year, int month)
    {
        if (symbol == "WIN") {
            if (month % 2 != 0) throw new TradingValidationException("WIN só vence em meses pares.");
            var fifteenth = new DateOnly(year, month, 15);
            var offset = ((int)DayOfWeek.Wednesday - (int)fifteenth.DayOfWeek + 7) % 7;
            var wed = offset <= 3 ? fifteenth.AddDays(offset) : fifteenth.AddDays(offset - 7);
            return B3Calendar.NextBusinessDay(wed);
        }
        if (symbol == "WDO") return B3Calendar.NextBusinessDay(new DateOnly(year, month, 1));
        throw new TradingValidationException($"Contrato B3 desconhecido: {symbol}.");
    }

    /// Contrato de referência (mais líquido) numa data: o próximo vencimento ainda não atingido.
    /// WDO: a liquidez já está no mês seguinte durante todo o mês corrente.
    public static (string Code, DateOnly Expiry, DateOnly RollBy) Current(string symbol, DateOnly day)
    {
        DateOnly expiry;
        if (symbol == "WIN") {
            var y = day.Year; var m = day.Month + day.Month % 2;
            if (m > 12) { m = 2; y++; }
            expiry = Expiry(symbol, y, m);
            if (day >= expiry) { m += 2; if (m > 12) { m -= 12; y++; } expiry = Expiry(symbol, y, m); }
        } else {
            var next = new DateOnly(day.Year, day.Month, 1).AddMonths(1);
            expiry = Expiry(symbol, next.Year, next.Month);
        }
        return (Code(symbol, expiry), expiry, B3Calendar.AddBusinessDays(expiry, -2));
    }
}

/// Dias úteis da B3: fins de semana e feriados nacionais (inclui Carnaval, Sexta-feira Santa, Corpus Christi,
/// Consciência Negra e véspera de Ano-Novo). Feriados extraordinários não entram.
public static class B3Calendar
{
    public static bool IsHoliday(DateOnly d)
    {
        if ((d.Month, d.Day) is (1, 1) or (4, 21) or (5, 1) or (9, 7) or (10, 12) or (11, 2) or (11, 15) or (12, 25) or (12, 24) or (12, 31)) return true;
        if (d.Month == 11 && d.Day == 20 && d.Year >= 2024) return true;
        var easter = Easter(d.Year);
        return d == easter.AddDays(-48) || d == easter.AddDays(-47) || d == easter.AddDays(-2) || d == easter.AddDays(60);
    }
    public static bool IsBusinessDay(DateOnly d) => d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday) && !IsHoliday(d);
    public static DateOnly NextBusinessDay(DateOnly d) { while (!IsBusinessDay(d)) d = d.AddDays(1); return d; }
    public static DateOnly AddBusinessDays(DateOnly d, int n)
    {
        var step = Math.Sign(n);
        for (var left = Math.Abs(n); left > 0;) { d = d.AddDays(step); if (IsBusinessDay(d)) left--; }
        return d;
    }
    public static DateOnly Easter(int y)
    {
        int a = y % 19, b = y / 100, c = y % 100, d = b / 4, e = b % 4, f = (b + 8) / 25, g = (b - f + 1) / 3, h = (19 * a + b - d - g + 15) % 30;
        int i = c / 4, k = c % 4, l = (32 + 2 * e + 2 * i - h - k) % 7, m = (a + 11 * h + 22 * l) / 451;
        int month = (h + l - 7 * m + 114) / 31, day = (h + l - 7 * m + 114) % 31 + 1;
        return new DateOnly(y, month, day);
    }
}

/// IR de day trade: 20% sobre o lucro líquido do mês, com prejuízo acumulado compensado nos meses seguintes.
public static class B3Tax
{
    public const double DayTradeRate = 0.20;
    public static IReadOnlyList<(string Month, double NetBrl, double TaxBrl)> DayTrade(IEnumerable<(string Month, double NetBrl)> months)
    {
        var carry = 0.0; var result = new List<(string, double, double)>();
        foreach (var (month, net) in months.OrderBy(m => m.Month, StringComparer.Ordinal)) {
            var basis = net + carry;
            if (basis > 0) { result.Add((month, net, Math.Round(basis * DayTradeRate, 2))); carry = 0; }
            else { result.Add((month, net, 0)); carry = basis; }
        }
        return result;
    }
}

/// Barra de 1 minuto no horário de Brasília (como o MT5 das corretoras B3 entrega).
public sealed record B3Bar(DateTime Time, double Open, double High, double Low, double Close, long Volume);
public sealed record B3Series(string Symbol, IReadOnlyList<B3Bar> Bars, string Source);
public interface IB3BarSource { Task<B3Series?> LoadAsync(string symbol, CancellationToken ct); }

public static class B3BarCsv
{
    /// Lê o CSV do coletor: cabeçalho time,open,high,low,close,tick_volume[,real_volume]; time = yyyy-MM-dd HH:mm[:ss] (Brasília).
    public static IReadOnlyList<B3Bar> Parse(TextReader reader)
    {
        var header = reader.ReadLine() ?? throw new InvalidDataException("CSV vazio.");
        var cols = header.Trim().Split(',').Select(c => c.Trim().ToLowerInvariant()).ToArray();
        int Col(string name) { var i = Array.IndexOf(cols, name); if (i < 0) throw new InvalidDataException($"CSV sem coluna {name}."); return i; }
        var (t, o, h, l, c) = (Col("time"), Col("open"), Col("high"), Col("low"), Col("close"));
        var v = Array.IndexOf(cols, "real_volume") is var rv and >= 0 ? rv : Array.IndexOf(cols, "tick_volume");
        var bars = new Dictionary<DateTime, B3Bar>();
        string? line; var n = 1;
        while ((line = reader.ReadLine()) is not null) {
            n++;
            if (string.IsNullOrWhiteSpace(line)) continue;
            var p = line.Split(',');
            var time = DateTime.ParseExact(p[t].Trim(), ["yyyy-MM-dd HH:mm:ss", "yyyy-MM-dd HH:mm"], CultureInfo.InvariantCulture, DateTimeStyles.None);
            double D(int i) => double.Parse(p[i], NumberStyles.Float, CultureInfo.InvariantCulture);
            var bar = new B3Bar(time, D(o), D(h), D(l), D(c), v >= 0 && v < p.Length ? (long)D(v) : 0);
            if (bar.Low <= 0 || bar.High < bar.Low || bar.Open < bar.Low || bar.Open > bar.High || bar.Close < bar.Low || bar.Close > bar.High)
                throw new InvalidDataException($"Barra incoerente na linha {n}.");
            bars[time] = bar; // duplicata: a última vence (coletor reescreve o minuto em aberto)
        }
        return bars.Values.OrderBy(b => b.Time).ToArray();
    }
}
