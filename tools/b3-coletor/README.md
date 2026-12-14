# Coletor MT5 do andar B3

Lê barras de 1 minuto do mini índice (WIN) e do mini dólar (WDO) do MetaTrader 5 da corretora e grava CSV
na pasta que a API lê (`B3Floor:DataDirectory`). Somente leitura: não envia ordem, não lê saldo e não guarda senha.

1. Instale o MetaTrader 5 da corretora (a mesma em que o trader opera), faça login e deixe aberto.
2. `py -m pip install MetaTrader5`
3. Primeira carga (todo o histórico que a corretora entregar):
   `py coletor_mt5.py --destino "%LOCALAPPDATA%\CriptoDashDemo\strategy-desk\data\b3" --desde 2019-01-01`
4. Durante o pregão: o mesmo comando com `--loop 60`.

Se a corretora usar outro nome para a série contínua, passe `--win NOME` e `--wdo NOME` (o erro lista os nomes disponíveis).
O horário gravado é o do servidor da corretora (Brasília nas corretoras B3).
