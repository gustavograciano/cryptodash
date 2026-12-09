import sys
import unittest
from datetime import UTC, date, datetime, timedelta
from decimal import Decimal
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / 'scripts'))
from feed import DAY, Feed, Unavailable, candle_payload, midnight, start_ms
from paper import mark, portfolio
from worker import cycle


D0 = date(2031, 1, 1)


class Clock:
    def __init__(self):
        self.stamp = midnight(D0) + timedelta(seconds=2)

    def bounds(self):
        return self.stamp, self.stamp + timedelta(milliseconds=50)

    def lower(self):
        return self.bounds()[0]

    def upper(self):
        return self.bounds()[1]

    def now(self):
        return self.upper()

    def evidence(self):
        return {'source': 'synthetic'}


class MemoryJournal:
    def __init__(self, hook=lambda *_: None):
        self.rows = []
        self.hook = hook

    def append(self, kind, day, payload):
        row = dict(seq=len(self.rows)+1, kind=kind, day=day, payload=payload)
        assert not any((e['kind'],e['day']) == (kind,day) for e in self.rows)
        self.rows.append(row)
        self.hook(kind, day, payload)
        return row

    def events(self):
        return self.rows.copy()


def raw(day):
    value = 200 + (day-D0).days
    return [start_ms(day),str(value),str(value+1),str(value-1),str(value),'1',
            start_ms(day+DAY)-1,'0',1,'0','0','0']


class Fixture:
    def __init__(self, clock, journal):
        self.clock, self.journal = clock, journal
        self.unavailable = False

    def closed(self, first, last):
        if self.unavailable:
            raise Unavailable()
        return {d: candle_payload(d, raw(d), self.clock.now())
                for d in (first+i*DAY for i in range((last-first).days+1))}

    def opening(self, day):
        assert any(e['kind']=='decision' and e['day']==day.isoformat() for e in self.journal.events())
        return {'price':raw(day)[1], 'collected_at':self.clock.now().isoformat()}

    def book(self):
        assert any(e['kind']=='decision' for e in self.journal.events())
        return {'bid':'199','ask':'201','observed_at':self.clock.now().isoformat()}


class WorkerTests(unittest.TestCase):
    def setUp(self):
        self.clock = Clock()
        self.journal = MemoryJournal()
        self.feed = Fixture(self.clock,self.journal)

    def tick(self):
        return cycle(self.journal, D0, self.feed, self.clock)

    def row(self, kind, day=D0):
        return next(e['payload'] for e in self.journal.rows if (e['kind'],e['day'])==(kind,day.isoformat()))

    def test_signal_commit_crossing_deadline_is_never_a_live_long(self):
        def slow_commit(kind, *_):
            if kind == 'signal':
                self.clock.stamp = midnight(D0)+timedelta(seconds=65)
        self.journal.hook = slow_commit
        self.tick()
        self.assertTrue(self.row('signal')['target'])
        self.assertFalse(self.row('decision_receipt')['accepted'])
        self.assertEqual((self.row('decision')['target'], self.row('decision')['status']), (0,'missing'))
        self.assertEqual(self.row('portfolio')['cash'], '250')

    def test_restart_with_timely_receipt_reuses_decision_exactly_once(self):
        def crash(kind,*_):
            if kind == 'decision_receipt':
                raise RuntimeError('power loss')
        self.journal.hook = crash
        with self.assertRaises(RuntimeError):
            self.tick()
        self.clock.stamp += timedelta(minutes=9)
        self.journal.hook = lambda *_: None
        self.tick()
        self.assertEqual(self.row('decision')['target'],1)
        self.assertEqual(self.row('decision')['status'],'on_time')
        self.assertEqual(self.row('portfolio')['side'],'BUY')
        count=len(self.journal.rows)
        self.tick()
        self.assertEqual(count,len(self.journal.rows))

    def test_pending_candle_does_not_create_an_early_missing_record(self):
        self.feed.unavailable=True
        self.tick()
        self.assertEqual(self.journal.rows,[])
        self.clock.stamp += timedelta(seconds=60)
        self.tick()
        self.assertEqual(self.row('decision')['status'],'missing')
        self.assertEqual(self.row('portfolio')['side'],'NONE')

    def test_six_missed_days_stop_and_do_not_create_a_backdated_signal(self):
        self.clock.stamp += 6*DAY
        self.assertEqual(self.tick()['status'],'INVALIDADO')
        self.assertFalse(any(e['kind']=='opening' for e in self.journal.rows))
        seen=len(self.journal.rows)
        self.tick()
        self.assertEqual(len(self.journal.rows),seen)

    def test_next_open_marks_before_trading_and_final_close_deducts_own_fee(self):
        self.tick()
        self.clock.stamp += DAY
        self.tick()
        self.assertEqual(self.row('portfolio',D0+DAY)['side'],'NONE')
        q=Decimal(self.row('portfolio')['quantity'])
        initial=Decimal('250')
        r=Decimal(self.row('mark')['return'])
        self.assertAlmostEqual(r, q*201/initial-1, places=24)
        buy=portfolio(None,1,'200')
        settled=mark(buy,'230','250',final=True)
        self.assertAlmostEqual(Decimal(settled['cash']), q*230*Decimal('0.9985'), places=24)
        self.assertEqual(Decimal(settled['quantity']),0)

    def test_feed_never_requests_an_unclosed_candle_in_the_signal_query(self):
        reader=Feed(clock=self.clock.now)
        calls=[]
        def market(endpoint, **params):
            calls.append((endpoint,params))
            return [raw(D0-DAY)]
        reader._get=market
        reader.closed(D0-DAY,D0-DAY)
        self.assertEqual(calls[0][1]['endTime'],start_ms(D0)-1)
        with self.assertRaises(Unavailable):
            reader.closed(D0,D0)
        self.assertEqual(len(calls),1)

    def test_ignore_contextual_future_values_in_opening_response(self):
        reader=Feed(clock=self.clock.now)
        row=raw(D0)
        row[2:6]=['never used']*4
        reader._get=lambda *_args,**_kw:[row]
        self.assertEqual(reader.opening(D0)['price'],'200')
        row[0]+=1
        with self.assertRaises(Unavailable):
            reader.opening(D0)


if __name__ == '__main__':
    unittest.main()
