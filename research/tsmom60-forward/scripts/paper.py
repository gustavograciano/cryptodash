"""Cash-and-quantity ledger for the forward paper. This never submits exchange orders."""
from decimal import Decimal, localcontext


FEE = Decimal('0.0015')
INITIAL = Decimal(250)
ZERO = Decimal(0)


def portfolio(previous, desired, price):
    with localcontext() as context:
        context.prec = 45
        cash = Decimal(previous['cash']) if previous else INITIAL
        btc = Decimal(previous['quantity']) if previous else ZERO
        fees = Decimal(previous['fees']) if previous else ZERO
        px = Decimal(price)
        if desired not in (0, 1) or not px.is_finite() or px <= 0:
            raise ValueError('Invalid target or opening')
        side, cost = 'NONE', ZERO
        if desired == 1 and btc == ZERO:
            btc = cash / (px * (1 + FEE))
            cost = btc * px * FEE
            side, cash = 'BUY', ZERO
        if desired == 0 and btc > ZERO:
            gross = btc * px
            cost = gross * FEE
            cash += gross-cost
            side, btc = 'SELL', ZERO
        return {'side': side, 'price': price, 'cash': str(cash), 'quantity': str(btc),
                'equity': str(cash+btc*px), 'cost': str(cost), 'fees': str(fees+cost)}


def mark(current, price, previous_equity, final=False):
    with localcontext() as context:
        context.prec = 45
        cash, btc, fees = (Decimal(current[k]) for k in ('cash','quantity','fees'))
        px = Decimal(price)
        if not px.is_finite() or px <= ZERO:
            raise ValueError('No valid price for mark')
        equity = cash + btc*px
        exit_cost = ZERO
        if final and btc:
            exit_cost = btc*px*FEE
            equity -= exit_cost
            cash, btc = equity, ZERO
            fees += exit_cost
        return {'equity': str(equity), 'return': str(equity/Decimal(previous_equity)-1),
                'final': final, 'cash': str(cash), 'quantity': str(btc), 'fees': str(fees),
                'cost': str(exit_cost), 'price': price}
