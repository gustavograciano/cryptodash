"""The sole strategy logic shared by the live paper ledger and the independent replay."""
from decimal import Decimal


def target(closes, valid=True):
    if not valid or len(closes) != 61:
        return 0
    prices = [Decimal(str(value)) for value in closes]
    if any(not value.is_finite() or value <= 0 for value in prices):
        return 0
    return int(prices[-1] > prices[0])
