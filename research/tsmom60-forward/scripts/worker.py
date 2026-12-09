"""One read-only market cycle of the preregistered forward test."""
import sys
from datetime import date, timedelta
from decimal import Decimal
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from feed import DAY, Unavailable, midnight, valid_bar
from paper import INITIAL, mark, portfolio
from rule import target


DEADLINE = timedelta(seconds=60)
INTERVALS = 1096


class Cycle:
    def __init__(self, journal, d0, feed, clock):
        self.journal, self.d0, self.feed, self.clock = journal, d0, feed, clock
        self.last = d0 + (INTERVALS - 1) * DAY
        self.rows = {(row['kind'], date.fromisoformat(row['day'])): row for row in journal.events()}

    def get(self, kind, day):
        row = self.rows.get((kind, day))
        return row['payload'] if row else None

    def write(self, kind, day, payload):
        row = self.journal.append(kind, day.isoformat(), payload)
        self.rows[(kind, day)] = row
        return row['payload']

    def incident(self, day, reason):
        if self.get('incident', day) is None:
            self.write('incident', day, {'reason': reason, 'observed_at': self.clock.now().isoformat()})

    def breached(self):
        days = sorted(day for kind, day in self.rows if kind == 'incident')
        if len(days) >= 15:
            return '15 incident days in total'
        return next(('more than five consecutive incident days'
                     for i in range(5, len(days)) if days[i]-days[i-5] == 5*DAY), None)

    def terminated(self):
        for (kind, _), row in self.rows.items():
            if kind in ('invalidated', 'stopped', 'stop', 'final_report'):
                return row['payload'].get('status', {'invalidated':'INVALIDADO', 'stopped':'ENCERRADO SEM VEREDITO'}.get(kind,'FINAL'))
        return None

    def invalidate(self, day, reason):
        self.write('invalidated', day, {'status': 'INVALIDADO', 'reason': reason})
        return 'INVALIDADO'

    def collect_closed(self, first, last):
        days = [first + i*DAY for i in range((last-first).days+1)]
        missing = [day for day in days if self.get('candle',day) is None]
        if missing:
            observed = self.feed.closed(missing[0], missing[-1])
            for day in (missing[0]+i*DAY for i in range((missing[-1]-missing[0]).days+1)):
                old = self.get('candle', day)
                if old and old['sha256'] != observed[day]['sha256']:
                    raise SourceRevision(f'Closed candle changed: {day}')
                opening = self.get('opening', day)
                if opening and Decimal(opening['price']) != Decimal(observed[day]['o']):
                    raise SourceRevision(f'Closed candle differs from the recorded opening: {day}')
                if not old:
                    self.write('candle', day, observed[day])
        return [self.get('candle', day) for day in days]

    def decide(self, day):
        if self.get('decision', day) is not None:
            return True
        start, end = midnight(day), midnight(day) + DEADLINE
        signal = self.get('signal', day)
        lower, upper = self.clock.bounds()
        if lower < start:
            return False
        if signal is None and upper < end:
            try:
                bars = self.collect_closed(day-61*DAY, day-DAY)
            except Unavailable:
                bars = []
            if bars and self.clock.upper() < end:
                valid = valid_bar(bars[-1]) and all(Decimal(b['c']) > 0 for b in bars)
                desired = target([b['c'] for b in bars], valid)
                signal = self.write('signal', day, {
                    'target': desired, 'status': 'on_time' if valid else 'invalid',
                    'input_sha256': [b['sha256'] for b in bars]})
        receipt = self.get('decision_receipt', day)
        if signal and not receipt:
            # Bounds are sampled AFTER Journal.append('signal') returned from its durable commit.
            lower, upper = self.clock.bounds()
            if upper >= end and lower < end:
                return False
            receipt = self.write('decision_receipt', day, {
                'accepted': start <= lower <= upper < end, 'lower_utc': lower.isoformat(),
                'upper_utc': upper.isoformat(), 'clock_evidence': self.clock.evidence()})
        if receipt and receipt['accepted']:
            status, desired, at = signal['status'], signal['target'], receipt['upper_utc']
            reason = 'fixed TSMOM60' if status == 'on_time' else 'invalid signal candle'
        elif self.clock.lower() >= end:
            status, desired, at = 'missing', 0, self.clock.now().isoformat()
            reason = 'no confirmed durable signal within the UTC window'
        else:
            return False
        if status != 'on_time':
            self.incident(day, reason)
        self.write('decision', day, {'target': desired, 'status': status, 'reason': reason, 'decided_at': at,
                   'input_sha256': signal['input_sha256'] if signal else []})
        return True

    def opening(self, day):
        observed = self.get('opening', day)
        if not observed:
            if self.get('decision', day) is None:
                raise ValueError('Cannot consult an opening before its decision')
            observed = self.feed.opening(day)
            candle = self.get('candle', day)
            if candle and Decimal(observed['price']) != Decimal(candle['o']):
                raise SourceRevision(f'Opening differs from the recorded candle: {day}')
            observed = self.write('opening', day, observed)
        return observed['price']

    def sample_book(self, day):
        if self.get('book', day) or self.clock.upper() >= midnight(day)+DEADLINE:
            return
        if self.get('decision', day) is None:
            return
        try:
            quote = self.feed.book()
        except Unavailable:
            return
        if self.clock.upper() < midnight(day)+DEADLINE:
            self.write('book', day, quote)

    def prior_mark(self, day):
        return self.get('mark', day-DAY)['equity'] if day > self.d0 else str(INITIAL)

    def execute(self, day, price):
        stored = self.get('portfolio', day)
        if stored:
            return
        if day > self.d0 and not self.get('mark', day-DAY):
            prev = self.get('portfolio', day-DAY)
            self.write('mark', day-DAY, mark(prev, price, self.prior_mark(day-DAY)))
        previous = self.get('portfolio', day-DAY)
        side = self.get('decision', day)['target']
        self.write('portfolio', day, portfolio(previous, side, price))

    def advance(self):
        terminal = self.terminated()
        if terminal:
            return terminal
        today = self.clock.lower().date()
        if today < self.d0:
            return 'AGUARDANDO D0'
        through = min(today, self.last)
        days = [self.d0+i*DAY for i in range((through-self.d0).days+1)]
        # First persist old missing days, then today's signal. No opening can influence a pending signal.
        for day in days:
            if self.get('decision', day) is None:
                self.decide(day)
                failure = self.breached()
                if failure:
                    return self.invalidate(day, failure)
        if through == today:
            self.sample_book(today)
        for day in days:
            if self.get('portfolio', day):
                continue
            if not self.get('decision', day):
                return 'AGUARDANDO FECHAMENTO CONFIRMADO'
            try:
                price = self.opening(day)
            except Unavailable:
                if day < today:
                    self.incident(day, 'official opening unavailable after day ended')
                    reason = self.breached()
                    if reason or today-day > 5*DAY:
                        return self.invalidate(day, reason or 'opening unresolved for more than five days')
                return 'ABERTURA PENDENTE'
            self.execute(day, price)
        # Late recoveries supply missing official candles as evidence, never retroactive signals.
        # At the normal daily boundary the entire history except the running day is already cached.
        for day in days:
            if day >= today or self.get('candle', day) is not None:
                continue
            try:
                self.collect_closed(day, day)
            except Unavailable:
                if today-day > DAY:
                    self.incident(day, 'official closed candle unavailable')
                    reason = self.breached()
                    if reason:
                        return self.invalidate(day, reason)
                    if day == self.last and today-day > 5*DAY:
                        return self.invalidate(day, 'final official settlement unresolved for more than five days')
                return 'CANDLE FECHADO PENDENTE'
        if today > self.last and not self.get('mark', self.last):
            bar = self.get('candle', self.last)
            if Decimal(bar['c']) <= 0:
                return self.invalidate(self.last, 'invalid final close')
            self.write('mark', self.last, mark(self.get('portfolio',self.last), bar['c'], self.prior_mark(self.last), final=True))
        return 'GRADE COMPLETA' if self.get('mark', self.last) else 'EM PAPER'


class SourceRevision(RuntimeError):
    pass


def cycle(journal, d0, feed, clock):
    worker = Cycle(journal, d0, feed, clock)
    try:
        status = worker.advance()
    except SourceRevision as exc:
        status = worker.invalidate(min(worker.last, clock.lower().date()), str(exc))
    return {'status': status, 'day': clock.now().date().isoformat()}


if __name__ == '__main__':
    raise SystemExit('Use service.py tick --config with the registered forward paper configuration')
