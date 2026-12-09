namespace CryptoDash.Application.Trading;

public record BookLevel(decimal Price, decimal Quantity);
public record PaperOrderBook(string Symbol,long ObservedAt,long LastUpdateId,IReadOnlyList<BookLevel> Bids,
    IReadOnlyList<BookLevel> Asks,string Source);
public record BookFillPreview(bool Allowed,string Reason,decimal Price,decimal SpreadBps,decimal Quantity);

public static class BookExecution
{
    public static BookFillPreview Price(PaperOrderBook? book,string symbol,string side,decimal quantity,decimal tick,long now,long signalAt) {
        BookFillPreview Deny(string reason)=>new(false,reason,0,0,quantity);
        if(book is null || book.Symbol!=symbol || book.ObservedAt<=signalAt || now-book.ObservedAt is <0 or >5000)
            return Deny("Book ausente, anterior ao sinal ou vencido; nenhum fill por kline.");
        if(side is not ("BUY" or "SELL") || quantity<=0 || tick<=0 || book.LastUpdateId<=0 || book.Bids.Count==0 || book.Asks.Count==0)
            return Deny("Book, lado ou quantidade inválidos.");
        bool Valid(IReadOnlyList<BookLevel> levels,bool bid)=>levels.All(l=>l.Price>0 && l.Quantity>0) &&
            levels.Zip(levels.Skip(1)).All(p=>bid?p.First.Price>p.Second.Price:p.First.Price<p.Second.Price);
        if(!Valid(book.Bids,true) || !Valid(book.Asks,false) || book.Asks[0].Price<book.Bids[0].Price || book.Asks[0].Price/book.Bids[0].Price>1.01m)
            return Deny("Book cruzado, desordenado ou spread excessivo.");
        var remaining=quantity;decimal gross=0;
        foreach(var level in side=="BUY"?book.Asks:book.Bids) {
            var take=Math.Min(remaining,level.Quantity);gross+=take*level.Price;remaining-=take;if(remaining==0)break;
        }
        if(remaining>0)return Deny("Profundidade insuficiente; não presumir liquidez além do snapshot.");
        var vwap=gross/quantity;
        var price=(side=="BUY"?decimal.Ceiling(vwap/tick):decimal.Floor(vwap/tick))*tick;
        return new(true,"VWAP do book público posterior ao sinal; taxa separada, sem slippage fixo adicional.",price,
            (book.Asks[0].Price-book.Bids[0].Price)/((book.Asks[0].Price+book.Bids[0].Price)/2)*10000,quantity);
    }
}
