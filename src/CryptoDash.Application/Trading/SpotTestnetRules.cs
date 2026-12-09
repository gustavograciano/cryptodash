namespace CryptoDash.Application.Trading;

public static class SpotTestnetRules
{
    public static void ValidateOptions(SpotTestnetOptions o)
    {
        if (o.LiveEnabled) throw new InvalidOperationException("Dinheiro real bloqueado por construção neste incremento.");
        if (o.OwnerUserId < 1 || o.MaxOrderQuote is <= 0 or > 1000 || o.MaxExposureQuote < o.MaxOrderQuote ||
            o.MaxExposureQuote > 10000 || o.MaxDailyBuyQuote is <= 0 or > 10000 || o.MaxDailyOrders is < 1 or > 100 || o.PollSeconds is < 5 or > 120)
            throw new InvalidOperationException("Limites explícitos da Testnet inválidos.");
    }
    public static decimal Validate(SpotOrderRequest r, SpotRules rules, SpotMarket market, DateTimeOffset now)
    {
        if (rules.Symbol != "BTCUSDT" || rules.Status != "TRADING" || rules.BaseAsset != "BTC" || rules.QuoteAsset != "USDT" ||
            now - rules.ReceivedAt > TimeSpan.FromSeconds(30) || now - market.ReceivedAt > TimeSpan.FromSeconds(5) ||
            rules.ReceivedAt > now.AddSeconds(5) || market.ReceivedAt > now.AddSeconds(5) || market.Price <= 0)
            throw new TradingValidationException("Metadados ou preço da Testnet ausentes, vencidos ou incompatíveis.");
        if (r.Side is not ("BUY" or "SELL") || r.Type is not ("LIMIT" or "MARKET" or "STOP_LOSS" or "TAKE_PROFIT") || !rules.OrderTypes.Contains(r.Type))
            throw new TradingValidationException("Tipo/lado não suportado pelo adaptador e pelos filtros atuais.");
        if (r.Type is "STOP_LOSS" or "TAKE_PROFIT" && r.Side != "SELL")
            throw new TradingValidationException("Ordens condicionais deste incremento somente reduzem posição Spot.");
        Check(r.Quantity, rules.MinQuantity, rules.MaxQuantity, rules.StepSize, "Quantidade");
        if (r.Type == "MARKET" || r.Type is "STOP_LOSS" or "TAKE_PROFIT")
            Check(r.Quantity, rules.MarketMinQuantity, rules.MarketMaxQuantity, rules.MarketStepSize, "Quantidade de mercado");
        if (r.Type == "LIMIT") Check(r.Price, rules.MinPrice, rules.MaxPrice, rules.TickSize, "Preço");
        else if (r.Price != 0) throw new TradingValidationException("Preço limite só se aplica à ordem LIMIT.");
        if (r.Type is "STOP_LOSS" or "TAKE_PROFIT")
        {
            Check(r.StopPrice, rules.MinPrice, rules.MaxPrice, rules.TickSize, "Gatilho");
            if ((r.Type == "STOP_LOSS" && r.StopPrice >= market.Price) || (r.Type == "TAKE_PROFIT" && r.StopPrice <= market.Price))
                throw new TradingValidationException("Gatilho deve ficar do lado correto do preço corrente.");
        }
        else if (r.StopPrice != 0) throw new TradingValidationException("Gatilho só se aplica a stop/target.");
        var reference = r.Type == "LIMIT" ? r.Price : market.Price;
        var notional = r.Quantity * reference;
        if (notional < rules.MinNotional || rules.MaxNotional > 0 && notional > rules.MaxNotional)
            throw new TradingValidationException("Notional fora dos filtros atuais da Testnet.");
        return reference;
    }
    private static void Check(decimal value, decimal min, decimal max, decimal step, string label)
    {
        if (value <= 0 || value < min || max > 0 && value > max || step > 0 && value % step != 0)
            throw new TradingValidationException($"{label} fora de mínimo, máximo ou incremento atual.");
    }
}
