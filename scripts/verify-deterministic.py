"""Production HTTP contract in an isolated temporary database; no exchange/AI traffic."""
import json,os,secrets,socket,subprocess,tempfile,time,urllib.request,urllib.error
from pathlib import Path
ROOT=Path(__file__).resolve().parents[1]
def main():
    with tempfile.TemporaryDirectory(prefix='cryptodash-deterministic-') as folder:
        with socket.socket() as sock:sock.bind(('127.0.0.1',0));port=sock.getsockname()[1]
        password='Acceptance-'+secrets.token_hex(12)+'!';jwt=secrets.token_hex(32)
        env={**os.environ,'ASPNETCORE_URLS':f'http://127.0.0.1:{port}','ASPNETCORE_ENVIRONMENT':'Development',
            'Database__Provider':'Sqlite','ConnectionStrings__Default':f'Data Source={Path(folder)/"test.db"};Pooling=False',
            'Jwt__Key':jwt,'Seed__UserEmail':'acceptance@quant.local','Seed__UserPassword':password,
            'Jobs__Enabled':'false','OfficeAgents__Enabled':'false','OfficeAgents__AutoMeetings':'false',
            'OfficeAgents__ApiKey':'','Anthropic__ApiKey':'','DailyDigest__Enabled':'false','DailyDigest__ApiKey':'',
            'AiPaper__Enabled':'false','ParallelPaper__Enabled':'false','PaperTrading__Enabled':'false',
            'BinanceSpotTestnet__Enabled':'false','BinanceSpotTestnet__LiveEnabled':'false','BinanceSpotTestnet__ApiKey':'','BinanceSpotTestnet__ApiSecret':''}
        base=f'http://127.0.0.1:{port}/api/v1';token=None
        def request(path,data=None):
            headers={'Content-Type':'application/json'}
            if token:headers['Authorization']='Bearer '+token
            q=urllib.request.Request(base+path,headers=headers,data=None if data is None else json.dumps(data).encode())
            with urllib.request.urlopen(q,timeout=15) as r:
                raw=r.read();return json.loads(raw) if raw else None
        def rejected(path,data,code):
            try:request(path,data)
            except urllib.error.HTTPError as e:assert e.code==code,(path,e.code,e.read());return
            raise AssertionError('Mutation accepted: '+path)
        with (Path(folder)/'api.log').open('w',encoding='utf-8') as log:
            process=subprocess.Popen(['dotnet',str(ROOT/'src/CryptoDash.Api/bin/Debug/net8.0/CryptoDash.Api.dll')],cwd=ROOT/'src/CryptoDash.Api',env=env,stdout=log,stderr=log,creationflags=subprocess.CREATE_NO_WINDOW if os.name=='nt' else 0)
            try:
                for _ in range(100):
                    if process.poll() is not None:raise RuntimeError((Path(folder)/'api.log').read_text())
                    try:
                        token=request('/auth/login',{'email':env['Seed__UserEmail'],'password':password})['token'];break
                    except (urllib.error.URLError,ConnectionError):time.sleep(.2)
                else:raise TimeoutError('Production API startup')
                state=request('/trading/deterministic');assert state['realMoneyEnabled'] is False and state['paperActivationAllowed'] is False and state['testnetActivationAllowed'] is False
                rejected('/trading/deterministic/activate',{},422)
                for path,data in [('/trading/paper',{}),('/trading/wallets',{}),('/trading/ai-paper',{}),('/trading/parallel-paper',{}),('/trading/office/agents/meetings',{'walletId':'00000000-0000-0000-0000-000000000001'})]:rejected(path,data,410)
                assert request('/trading/wallets')==[]
                assert request('/trading/deterministic/digest')['ordersAuthorized'] is False
                office=request('/trading/office');assert office['realMoneyEnabled'] is False and office['generativeAiCalls']==0
                assert request('/trading/wallets')==[]
                token=None;rejected('/trading/deterministic',None,401)
                print(json.dumps({'productionHttpContract':'PASS','mutationsRetired':True,'noWalletCreated':True,'realMoneyEnabled':False,'paidCalls':0}))
            finally:
                process.terminate()
                try:process.wait(timeout=10)
                except subprocess.TimeoutExpired:process.kill();process.wait(timeout=5)
if __name__=='__main__':main()
