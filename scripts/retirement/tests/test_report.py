import unittest,sys,sqlite3,json,hashlib
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parents[1]))
from report import wallet_report,D,money
class ReportTests(unittest.TestCase):
    def test_no_calls_is_zero_and_realized_is_not_btc_appreciation(self):
        c=sqlite3.connect(':memory:');c.row_factory=sqlite3.Row
        c.executescript('''CREATE TABLE ai_paper_scenarios(wallet_id,ends_at,last_mark_at,started_at,last_equity_brl,initial_btc_brl,initial_cash_brl,seed_quantity,last_price_brl);
CREATE TABLE ai_paper_extensions(wallet_id,rules_json,rules_hash,baseline_json,frozen_at);
CREATE TABLE trading_fills(OrderId,Time,RealizedPnl,Commission,AssetDelta);
CREATE TABLE trading_orders(Id,DecisionId,Status);
CREATE TABLE trading_decisions(Id,WalletId);
CREATE TABLE office_agent_calls(run_id,created_at,actual_micros,reserved_micros,state);
CREATE TABLE office_agent_runs(id,wallet_id);
CREATE TABLE parallel_agent_reservations(wallet_id,created_at,actual_micros,reserved_micros,state);''')
        rules=json.dumps({'runtime':json.dumps({'realMoneyEnabled':False,'testnetEnabled':False,'liveEnabled':False})})
        baseline=json.dumps({'EquityBrl':1500,'RealizedBrl':0,'Quantity':.002,'PriceBrl':250000})
        c.execute('INSERT INTO ai_paper_scenarios VALUES(?,?,?,?,?,?,?,?,?)',('w',100,99,0,1510,500,1000,.002,255000))
        c.execute('INSERT INTO ai_paper_extensions VALUES(?,?,?,?,?)',('w',rules,hashlib.sha256(rules.encode()).hexdigest(),baseline,0))
        a=wallet_report(c,c,'w','local',100,D('5'))
        self.assertEqual(a['lifetime']['realizedBrl'],'0.00');self.assertEqual(a['lifetime']['initialBtcChangeBrl'],'10.00');self.assertEqual(a['lifetime']['incrementalTradingBrl'],'0.00')
        self.assertEqual(a['frozenPhase']['aiUsd'],'0');self.assertEqual(a['lifetime']['conservativeNetBrl'],'10.00')
        c.execute('INSERT INTO parallel_agent_reservations VALUES(?,?,?,?,?)',('w',1,1000,10000,'Unknown'))
        b=wallet_report(c,c,'w','shared',100,D('5'))
        self.assertEqual(b['lifetime']['aiUsd'],'0.001');self.assertEqual(b['lifetime']['uncertainAiUsd'],'0.009')
        self.assertEqual(b['lifetime']['conservativeNetBrl'],'9.95')
if __name__=='__main__':unittest.main()
