using System.Globalization;
using CryptoDash.Application.Trading;
using CryptoDash.Application.Trading.B3;
using Xunit;
namespace CryptoDash.Application.Tests;

public class B3FloorTests
{
    private static DateOnly D(string s) => DateOnly.Parse(s, CultureInfo.InvariantCulture);

    [Fact] public void Contract_codes_and_expiries_follow_B3_rules() {
        Assert.Equal(D("2026-12-16"), B3Contracts.Expiry("WIN", 2026, 12)); // quarta mais próxima de 15/12/2026 (terça)
        Assert.Equal(D("2027-02-17"), B3Contracts.Expiry("WIN", 2027, 2));
        Assert.Equal("WINZ26", B3Contracts.Current("WIN", D("2026-12-14")).Code);
        Assert.Equal("WING27", B3Contracts.Current("WIN", D("2026-12-16")).Code); // no dia do vencimento a referência já é o próximo
        Assert.Equal("WING27", B3Contracts.Current("WIN", D("2027-01-10")).Code);
        Assert.Equal("WDOF27", B3Contracts.Current("WDO", D("2026-12-14")).Code);
        Assert.Equal(D("2027-01-04"), B3Contracts.Current("WDO", D("2026-12-14")).Expiry); // 01/01 é feriado; 02 e 03 fim de semana
        Assert.Equal(D("2026-12-14"), B3Contracts.Current("WIN", D("2026-12-14")).RollBy);
    }

    [Fact] public void Calendar_knows_moving_holidays() {
        Assert.Equal(D("2026-04-05"), B3Calendar.Easter(2026));
        Assert.True(B3Calendar.IsHoliday(D("2026-02-16")) && B3Calendar.IsHoliday(D("2026-02-17"))); // Carnaval
        Assert.True(B3Calendar.IsHoliday(D("2026-04-03"))); // Sexta-feira Santa
        Assert.True(B3Calendar.IsHoliday(D("2026-06-04"))); // Corpus Christi
        Assert.True(B3Calendar.IsBusinessDay(D("2026-12-14")));
    }

    [Fact] public void Costs_match_the_B3_table_with_one_tick_of_slippage() {
        Assert.Equal(2.50, B3Contracts.Win.RoundTripBrl(5.8, 1), 6);             // R$0,25 + R$1 por lado
        Assert.Equal(12.5, 2 * B3Contracts.Win.CostPerSidePoints(5.8, 1), 6);    // 12,5 pontos
        Assert.Equal(2 * (0.20 * 5.8 + 5), B3Contracts.Wdo.RoundTripBrl(5.8, 1), 6);
    }

    [Fact] public void Day_trade_tax_compensates_previous_losses() {
        var t = B3Tax.DayTrade([("2026-01", -100), ("2026-02", 300), ("2026-03", 50)]);
        Assert.Equal(0, t[0].TaxBrl); Assert.Equal(40, t[1].TaxBrl); Assert.Equal(10, t[2].TaxBrl);
    }

    private static List<B3Bar> Session(DateOnly day, Func<int, double> price) {
        var bars = new List<B3Bar>(); var t = day.ToDateTime(new TimeOnly(9, 0));
        for (var i = 0; i < 9 * 60; i++) { var o = price(i); var c = price(i + 1); bars.Add(new(t.AddMinutes(i), o, Math.Max(o, c) + 5, Math.Min(o, c) - 5, c, 10)); }
        return bars;
    }

    [Fact] public void Breakout_buys_after_the_range_and_flattens_by_the_cutoff() {
        // Faixa 09:00-10:00 lateral perto de 100.000; depois sobe 10 pontos por minuto.
        var bars = Session(D("2026-12-14"), i => i < 60 ? 100_000 + (i % 2) * 10 : 100_000 + (i - 59) * 10);
        var days = OpeningRangeBreakout.Run(B3Contracts.Win, bars, new TimeOnly(10, 0), new TimeOnly(17, 50), 6.25);
        var tr = Assert.Single(days).Trade!;
        Assert.Equal(1, tr.Side); Assert.Equal("Zeragem", tr.ExitReason); Assert.Equal("17:49", tr.ExitTime);
        Assert.Equal(tr.Exit - tr.Entry - 12.5, tr.Points, 6);
        Assert.Equal(tr.Points * 0.2, tr.NetBrl, 2);
    }

    [Fact] public void Stop_is_hit_on_the_opposite_side_of_the_range() {
        var bars = Session(D("2026-12-14"), i => i < 61 ? 100_000 + (i % 2) * 100 : i < 70 ? 100_400 : 99_000);
        var tr = OpeningRangeBreakout.Run(B3Contracts.Win, bars, new TimeOnly(10, 0), new TimeOnly(17, 50), 6.25).Single().Trade!;
        Assert.Equal(1, tr.Side); Assert.Equal("Stop", tr.ExitReason); Assert.True(tr.Exit <= 100_000 - 5); // mínima da faixa (ou pior, no gap)
    }

    [Fact] public void Decisions_never_use_future_bars() {
        var bars = Session(D("2026-12-14"), i => 100_000 + 300 * Math.Sin(i / 37.0) + i);
        var full = OpeningRangeBreakout.Run(B3Contracts.Win, bars, new TimeOnly(10, 0), new TimeOnly(17, 50), 6.25).Single().Trade!;
        var cutAt = bars.FindIndex(b => b.Time.ToString("HH:mm", CultureInfo.InvariantCulture) == full.EntryTime) + 1;
        var partial = OpeningRangeBreakout.Run(B3Contracts.Win, bars.Take(cutAt + 1).ToList(), new TimeOnly(10, 0), new TimeOnly(17, 50), 6.25).Single().Trade!;
        Assert.Equal(full.Side, partial.Side); Assert.Equal(full.Entry, partial.Entry); Assert.Equal(full.EntryTime, partial.EntryTime);
    }

    [Fact] public void Report_hides_the_sealed_period_and_waits_for_data() {
        var o = new B3FloorOptions { PaperStart = "2026-12-15", HoldoutFrom = "2025-01-01" };
        var now = DateTimeOffset.Parse("2026-12-17T21:00:00Z", CultureInfo.InvariantCulture);
        var empty = B3FloorService.Build(new Dictionary<string, B3Series?>(), o, now);
        Assert.Equal("AguardandoDados", empty.State); Assert.False(empty.RealMoneyEnabled);
        Assert.Equal(5, empty.Agents.Count); Assert.Equal(3, empty.Agents.Count(a => a.Status == "AguardandoRegra"));

        var bars = new List<B3Bar>();
        foreach (var day in new[] { "2024-12-10", "2025-06-10", "2026-12-15", "2026-12-16" })
            bars.AddRange(Session(D(day), i => i < 60 ? 100_000 + (i % 2) * 10 : 100_000 + (i - 59) * 10));
        var r = B3FloorService.Build(new Dictionary<string, B3Series?> { ["WIN"] = new("WIN", bars, "teste") }, o, now);
        var win = r.Agents.Single(a => a.Id == "orb-win");
        Assert.Equal("Rodando", r.State);
        Assert.Equal(1, win.Development!.Sessions);              // só 2024; 2025 está lacrado
        Assert.Equal("2026-12-15", win.Paper!.From); Assert.Equal(2, win.Paper.Sessions);
        Assert.Equal("EmObservacao", win.CutStatus);
        Assert.Equal("2026-12-14", r.HoldoutTo);
    }

    [Fact] public void Csv_parser_reads_collector_output_and_rejects_bad_bars() {
        var csv = "time,open,high,low,close,tick_volume,real_volume\n2026-12-14 09:00:00,100,105,99,104,10,20\n2026-12-14 09:01:00,104,106,103,105,5,7\n";
        var bars = B3BarCsv.Parse(new StringReader(csv));
        Assert.Equal(2, bars.Count); Assert.Equal(20, bars[0].Volume);
        Assert.Throws<InvalidDataException>(() => B3BarCsv.Parse(new StringReader("time,open,high,low,close\n2026-12-14 09:00,100,90,99,104\n")));
    }
}
