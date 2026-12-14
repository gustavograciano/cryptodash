"""Coletor do andar B3: lê barras de 1 minuto de WIN e WDO do MetaTrader 5 da corretora e grava CSV.

Somente leitura. Não envia ordem, não lê saldo e não guarda senha: usa o terminal MT5 já aberto e logado.

Uso (Windows, com o MT5 da corretora aberto):
    py -m pip install MetaTrader5
    py coletor_mt5.py --destino "%LOCALAPPDATA%\\CriptoDashDemo\\strategy-desk\\data\\b3" --desde 2019-01-01
    py coletor_mt5.py --destino ... --loop 60      # atualiza a cada 60 s durante o pregão

Saída: {destino}/WIN_M1.csv e {destino}/WDO_M1.csv com time,open,high,low,close,tick_volume,real_volume.
O horário é o do servidor da corretora (Brasília nas corretoras B3). A série contínua (WIN$/WDO$) é a
que a corretora monta; a API reconstrói o código do contrato vigente pela data.
"""
from __future__ import annotations

import argparse
import csv
import datetime as dt
import os
import sys
import time

# Nomes comuns da série contínua nas corretoras. O primeiro que existir no terminal é usado.
CANDIDATOS = {
    "WIN": ["WIN$", "WIN$N", "WIN$D", "WIN@N", "WIN@"],
    "WDO": ["WDO$", "WDO$N", "WDO$D", "WDO@N", "WDO@"],
}
CABECALHO = ["time", "open", "high", "low", "close", "tick_volume", "real_volume"]
BLOCO = dt.timedelta(days=20)  # o MT5 limita o tamanho de cada pedido


def escolher_simbolo(mt5, base: str, forcado: str | None) -> str:
    nomes = [forcado] if forcado else CANDIDATOS[base]
    for nome in nomes:
        if mt5.symbol_select(nome, True):
            return nome
    disponiveis = [s.name for s in (mt5.symbols_get(f"*{base}*") or [])][:20]
    raise SystemExit(f"Não achei a série contínua de {base}. Tentei {nomes}. Disponíveis: {disponiveis}. Use --{base.lower()} NOME.")


def ultima_barra(caminho: str) -> dt.datetime | None:
    if not os.path.exists(caminho) or os.path.getsize(caminho) == 0:
        return None
    with open(caminho, "rb") as f:
        f.seek(0, os.SEEK_END)
        f.seek(max(0, f.tell() - 4096))
        linhas = f.read().decode("utf-8", "replace").strip().splitlines()
    for linha in reversed(linhas):
        campo = linha.split(",")[0]
        try:
            return dt.datetime.strptime(campo, "%Y-%m-%d %H:%M:%S")
        except ValueError:
            continue
    return None


def coletar(mt5, simbolo: str, desde: dt.datetime, ate: dt.datetime):
    inicio = desde
    while inicio < ate:
        fim = min(inicio + BLOCO, ate)
        # O MT5 grava o horário do servidor (Brasília) como se fosse UTC; pedimos e lemos nessa mesma convenção.
        utc = dt.timezone.utc
        barras = mt5.copy_rates_range(simbolo, mt5.TIMEFRAME_M1, inicio.replace(tzinfo=utc), fim.replace(tzinfo=utc))
        if barras is not None:
            for b in barras:
                yield (dt.datetime.fromtimestamp(int(b["time"]), tz=utc).replace(tzinfo=None), b)
        inicio = fim


def atualizar(mt5, base: str, simbolo: str, destino: str, desde: dt.datetime) -> int:
    caminho = os.path.join(destino, f"{base}_M1.csv")
    ultima = ultima_barra(caminho)
    # Reescreve a partir da última barra gravada: o minuto em aberto pode ter mudado.
    inicio = ultima if ultima else desde
    agora = dt.datetime.now() + dt.timedelta(days=1)
    novas = [(t, b) for t, b in coletar(mt5, simbolo, inicio, agora) if ultima is None or t > ultima]
    if not novas:
        return 0
    novo = not os.path.exists(caminho)
    with open(caminho, "a", newline="", encoding="utf-8") as f:
        w = csv.writer(f)
        if novo:
            w.writerow(CABECALHO)
        for t, b in novas:
            w.writerow([t.strftime("%Y-%m-%d %H:%M:%S"), b["open"], b["high"], b["low"], b["close"], int(b["tick_volume"]), int(b["real_volume"])])
    return len(novas)


def main() -> int:
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument("--destino", required=True, help="Pasta lida pela API (B3Floor:DataDirectory)")
    p.add_argument("--desde", default="2019-01-01", help="Início do histórico na primeira carga (yyyy-mm-dd)")
    p.add_argument("--loop", type=int, default=0, help="Se > 0, repete a cada N segundos")
    p.add_argument("--win", help="Nome exato da série contínua do WIN no seu MT5")
    p.add_argument("--wdo", help="Nome exato da série contínua do WDO no seu MT5")
    a = p.parse_args()
    try:
        import MetaTrader5 as mt5  # type: ignore
    except ImportError:
        print("Instale a biblioteca: py -m pip install MetaTrader5", file=sys.stderr)
        return 2
    if not mt5.initialize():
        print(f"Não consegui conectar ao MetaTrader 5 aberto: {mt5.last_error()}", file=sys.stderr)
        return 3
    try:
        os.makedirs(a.destino, exist_ok=True)
        desde = dt.datetime.strptime(a.desde, "%Y-%m-%d")
        simbolos = {"WIN": escolher_simbolo(mt5, "WIN", a.win), "WDO": escolher_simbolo(mt5, "WDO", a.wdo)}
        while True:
            for base, simbolo in simbolos.items():
                n = atualizar(mt5, base, simbolo, a.destino, desde)
                print(f"{dt.datetime.now():%H:%M:%S} {base} ({simbolo}): +{n} barras", flush=True)
            if a.loop <= 0:
                return 0
            time.sleep(a.loop)
    finally:
        mt5.shutdown()


if __name__ == "__main__":
    raise SystemExit(main())
