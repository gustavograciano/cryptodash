# Continuidade — 07/12/2026

Primeiro incremento vertical implementado sobre `8d96c84`: demo offline de BTCUSDT/1h, sinal/risco/ordem/reserva/fill/razão, PostgreSQL e SQLite novos, três telas, duas regras experimentais, pausa persistente e falha de conexão injetada.

Verificações: 113 testes antigos após corrigir SDK; 121 na suíte ampliada; frontend 18 testes; build React; aceite HTTP com reinício real nos dois bancos; migração PostgreSQL do esquema anterior preservando sentinela; 315 testes da skill externa. Veja resultados e limites nos documentos deste diretório.

Falhas encontradas durante implementação e corrigidas: migração inicialmente gerada com provider SQLite (descartada e regenerada para Npgsql); ordem de coleções EF não garantida no PostgreSQL (ordenação temporal explícita); tamanho da reserva após lucro; relógio compartilhado de estratégias; import lazy do frontend e origem CORS do teste em porta alternativa. Uma compilação foi interrompida por DLL da API de demo aberta; passou após encerrar o processo de teste.

Próxima fatia: feed público/ingestão contínua com dataset escalável e worker paper, sem alterar o motor para olhar o futuro. Não habilitar dinheiro real nem tratar filtros fixos como exchangeInfo atual. O caminho de Testnet e live não está implementado. Não há contrato Maestri no checkout.

Reproduzir: comandos em `README.md` e `scripts/verify-quant.py`; jobs externos desabilitados na demo. `quant-verification.yml` executa testes/build e aceite SQLite no GitHub. Leia o resultado remoto antes de afirmar CI verde.

Pendência de dependências: npm audit caiu de 19 para 8 após correções compatíveis; atualização principal de router/Vitest precisa de incremento próprio. Não há deploy de produção nesta entrega.
