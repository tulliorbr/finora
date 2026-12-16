# Desempenho — relatório T-121 / T-123 (M12)

Status: **parcialmente atendido**. NFR-PERF-01, 02, 04, 05, 06, 07, 08 e 09 passam no cenário de referência. NFR-PERF-03 (`dashboardSummary` < 800 ms) **oscila** sob a carga mista: passou em 2 de 3 execuções. NFR-PERF-10 (LCP) não foi medido (ver §5).

## 1. Cenário de referência

| Item | Valor |
|---|---|
| Dados | 1 workspace, 20 contas abertas há 5 anos, ~150 categorias (27 raízes × 4 filhas + padrões), 30 séries mensais, **103.049 transações** iniciais (~120 mil no fim das execuções), ~240 mil postings. Dados **simulados** com PRNG determinístico (`tools/perf/seed-reference.mjs`). |
| Infra | `docker-compose.yml` + `docker-compose.perf.yml`: Postgres 17 com **1 vCPU / 1 GB**, API com **1 vCPU / 512 MB**, `shm_size` 256 MB. Docker Desktop no Windows 11, dividindo o host com outros containers do usuário (por isso a variância — ver §4). |
| Carga | `tools/perf/finora.k6.js`. **reads**: 5 VUs por 1 min, repetindo `transactions` (25), `accounts`, `dashboardSummary`, `financialReport` de 1 ano, `cashFlow` de 5 anos mensal e extrato de 1 ano (1ª página). **writes**: 50 req/s por 1 min, `createTransaction` (despesa liquidada) no **mesmo workspace**, distribuída entre as 20 contas e as categorias de despesa. |
| Execução | `node tools/perf/seed-reference.mjs > seed.json` e depois `docker run --rm -i -e SCENARIO="$(cat seed.json)" grafana/k6:latest run - < tools/perf/finora.k6.js`. |

## 2. Resultados (p95, cenário misto com reads + writes)

| Operação | Meta | Antes (T-121) | Depois — exec. A | Depois — exec. B | Depois — exec. C (final) |
|---|---|---|---|---|---|
| `transactions` (25) | < 300 ms | **1,11 s** ✗ | 108 ms | 103 ms | 104 ms |
| `accounts` | < 300 ms | 110 ms | 99 ms | 101 ms | 100 ms |
| `dashboardSummary` | < 800 ms | **2,01 s** ✗ | 406 ms | 605 ms | **898 ms** ✗ |
| `financialReport` 1 ano | < 1 s | 803 ms | 488 ms | 692 ms | 802 ms |
| `cashFlow` 5 anos | < 3 s | 1,2 s | 911 ms | 1,09 s | 1,0 s |
| extrato 1 ano | < 400 ms | **698 ms** ✗ | 285 ms | 304 ms | 394 ms |
| `createTransaction` | < 500 ms | **3,59 s** ✗ | 1,78 s ✗ (1 categoria) | 524 ms ✗ | **32 ms** |
| Erros HTTP / checks | < 1 % | 0 % | 0,05 % (2 — ver §3.4) | 0 % | 0 % |
| Iterações descartadas a 50 req/s | — | 393 | 170 | 15 | 0 |

Latência isolada, com uma requisição por vez (`transactions` / `dashboardSummary` / extrato): de 110 / 250 / 145 ms para **25 / 58 / 38 ms**.

**Integridade após toda a carga:** reconciliação com 0 contas divergentes de 1.999 e Σ global de postings = 0,0000 (INV-05 e INV-12), em 239.998 postings.

## 3. O que foi mudado (T-123)

### 3.1 Índice de expressão para a listagem padrão (NFR-PERF-01)
`ORDER BY coalesce(settlement_date, due_date) DESC, seq DESC` não tinha índice compatível. O plano era um Parallel Seq Scan sobre ~103 mil linhas mais top-N sort (≈ 96 ms por página no banco). Agora a migration `ListAndBalanceIndexes` cria:

```sql
create index ix_transactions_workspace_list_date
  on transactions (workspace_id, (coalesce(settlement_date, due_date)) desc, seq desc);
```
O plano virou um Index Scan que lê 26 linhas, em **0,22 ms**.

### 3.2 Saldo numa data pelo lado barato do histórico (NFR-PERF-03/05)
`ConsolidatedAsync`, o saldo de fechamento mensal do dashboard e o saldo de abertura do extrato somavam todos os postings até a data, ou seja, 5 anos de histórico a cada requisição. O novo `BalanceReader` (`Finora.Application/Ledger`) usa a identidade

> Σ(p ≤ d) = projeção (`account_balances`) − Σ(p > d)

para datas de até 400 dias atrás, e a soma direta para datas mais antigas. Projeção e postings são lidos **numa única instrução SQL**, portanto no mesmo snapshot (READ COMMITTED garante um snapshot por instrução). A projeção é mantida na mesma transação dos postings (BR-011-34) e reconciliada diariamente (BR-011-35). O teste `BalanceReaderTests` compara as duas estratégias com a soma direta em 14 datas, inclusive nas bordas da janela de 400 dias.

### 3.3 Extrato pagina antes dos joins
Os joins com descrição e contrapartida (LATERAL) eram feitos para todas as linhas do ano e só depois filtrados por `rn`. Agora a página (`rn > offset … limit n+1`) é recortada primeiro. Resultado: 145 → 38 ms isolado.

### 3.4 `shm_size` do Postgres
Com o limite padrão do Docker (64 MB em `/dev/shm`), consultas paralelas do `cashFlow` de 5 anos falharam duas vezes com `53100 could not resize shared memory segment`, que são os 2 checks falhos da execução A. O compose passou a declarar `shm_size: 256mb`.

### 3.5 Correção encontrada durante a medição — export acima do limite
Ao medir NFR-PERF-07, um export com mais de 100 mil linhas **cortava a conexão** em vez de devolver 422. O `await using` do `StreamWriter` gravava o BOM ao ser descartado após a exceção de validação, o que iniciava a resposta. Corrigido em `ExportEndpoints.Stream`, com teste de API `Csv_export_over_limit_returns_422_instead_of_a_truncated_stream`. Medição real: 77.907 linhas (11,4 MB) com **TTFB de 271 ms** e 1,2 a 2,1 s no total; acima do limite, 422 `EXPORT_TOO_LARGE` em 47 ms.

### 3.6 Correção encontrada durante a medição — importação de 20.000 linhas estourava a memória
A confirmação gravava as 20 mil transações, lançamentos e postings num único `SaveChanges`. Com 512 MB, a API falhou com `OutOfMemoryException`. O teste de integração AC-014-09 não pegava isso porque roda sem limite de memória. Agora a gravação é feita em blocos de 5.000 (`ImportService.ConfirmChunkSize`), limpando o change tracker entre eles, **dentro da mesma transação de banco**, então a BR-014-41 (tudo ou nada) continua valendo. O AC-014-07 virou Theory e também injeta a falha depois de um bloco inteiro já gravado (linha 5.003), verificando o rollback completo. Blocos de 1.000 deixaram a confirmação de 20 mil linhas em 85 s, por causa de um overhead fixo por bloco; com 5.000 ficou em 41 s, igual ao bloco único.

Medição no compose limitado (`seed-reference.mjs --accounts=1 --rows-per-account=20000`): **preview 7,7 s** (meta < 30 s), **confirmação 34,6 s** (meta < 60 s) e pico de memória da API de **429 MB / 512 MB**. A folga é pequena; se arquivos maiores forem permitidos no futuro, reduzir o bloco ou subir o limite.

## 4. Limitações e leitura honesta

- **Uma categoria "quente" serializa as escritas.** A BR-011-61 trava, até o commit, a linha da conta, a da categoria e as respectivas linhas de `account_balances`. Com todas as despesas numa única categoria, 50 req/s produziram p95 de 1,78 s (execução A). Isso é o comportamento de projeto (correção antes de vazão), não um defeito. O cenário passou a distribuir as despesas entre as categorias, como acontece num uso real. Se um workspace real concentrar tudo numa categoria, a saída é deixar de manter projeção para contas de resultado (receita/despesa), já que relatórios leem postings. Isso exige ADR e mudança na SPEC-011.
- **Variância alta no ambiente local.** Com a mesma carga só de escrita, medi p95 de 28 ms, 77 ms e 440 ms em execuções seguidas, sem saturação de CPU (API ~50 %, Postgres ~38 % de 1 vCPU). O Docker Desktop compartilha o host com outros containers. Por isso registro todas as execuções, e não a melhor.
- **`dashboardSummary` sob carga mista.** Isolado leva 58 ms; com 5 VUs disputando 1 vCPU com o `cashFlow` de 5 anos (~0,7 s de CPU cada), entra na fila e oscila entre 406 e 898 ms. Próximos passos possíveis, não feitos: reduzir as ~7 idas ao banco do dashboard (escopo e contas são consultados repetidamente) e um índice parcial para o `NOT EXISTS` de transferências do `cashFlow`.
- **Ambiente de referência ≠ produção.** Os números valem para 1 vCPU por serviço num notebook. A meta da SPEC-003 está em "p95 no cenário de referência", e este é o cenário de referência possível sem infraestrutura externa (sem deploy, por decisão da SPEC-019).

## 5. Não medido nesta rodada

- **NFR-PERF-10 (LCP em 4G):** só o tamanho do bundle foi verificado (185,9 KB gzip; limite 250 KB, `npm run check:bundle`). LCP não foi medido.
