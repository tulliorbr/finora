import { useState } from 'react';
import { useQuery } from '@apollo/client/react';
import { graphql } from '../gql';
import type { Granularity, ReportRegime } from '../gql/graphql';
import { DataState, Money, PageHeader } from '../components/ui';
import { DatePicker, Select } from '../components/controls';
import { BarList, GroupedColumns, StatTile } from '../components/charts';
import { AccountOptionsQuery } from '../features/queries';
import { useWorkspace } from '../auth/session';
import { useToast } from '../components/toast';
import { addMonths, formatDate, monthEnd, monthLabel, monthStart, todayIn } from '../lib/dates';
import { downloadCsv } from '../lib/rest';
import { nodesOf } from '../lib/graph';
import Big from 'big.js';

const ReportQuery = graphql(`
  query FinancialReport($filter: ReportFilterInput!, $level: CategoryLevel!) {
    financialReport(filter: $filter, categoryLevel: $level) {
      currency generatedAt
      totals { income expenses result }
      monthly { year month income expenses result partial }
      byCategory { income { categoryId name amount percentage } expenses { categoryId name amount percentage } nonPositive { categoryId name amount } }
    }
  }
`);

const CashFlowQuery = graphql(`
  query CashFlow($from: LocalDate!, $to: LocalDate!, $granularity: Granularity!, $accountIds: [UUID!]) {
    cashFlow(from: $from, to: $to, granularity: $granularity, accountIds: $accountIds) {
      currency
      buckets { start end openingBalance inflows outflows closingBalance projectedInflows projectedOutflows projectedClosingBalance isProjected }
    }
  }
`);

const CompareQuery = graphql(`
  query PeriodComparison($aFrom: LocalDate!, $aTo: LocalDate!, $bFrom: LocalDate!, $bTo: LocalDate!, $regime: ReportRegime!, $accountIds: [UUID!]) {
    periodComparison(aFrom: $aFrom, aTo: $aTo, bFrom: $bFrom, bTo: $bTo, regime: $regime, accountIds: $accountIds) {
      income { a b delta deltaPercent }
      expenses { a b delta deltaPercent }
      result { a b delta deltaPercent }
      byCategory { categoryId name kind values { a b delta deltaPercent } }
    }
  }
`);

type Tab = 'result' | 'category' | 'cashflow' | 'compare';
const TABS: [Tab, string][] = [['result', 'Resultado'], ['category', 'Por categoria'], ['cashflow', 'Fluxo de caixa'], ['compare', 'Comparar']];

export default function Reports() {
  const { workspace } = useWorkspace();
  const toast = useToast();
  const today = todayIn(workspace.timeZone);
  const [tab, setTab] = useState<Tab>('result');
  const [from, setFrom] = useState(monthStart(addMonths(today, -5)));
  const [to, setTo] = useState(monthEnd(today));
  const [regime, setRegime] = useState<ReportRegime>('CASH');
  const [accountId, setAccountId] = useState('');
  const accounts = useQuery(AccountOptionsQuery);
  const accountIds = accountId ? [accountId] : null;
  const period = `${formatDate(from)} a ${formatDate(to)} · ${regime === 'CASH' ? 'regime de caixa' : 'regime de competência'}`;

  const exportCsv = () => downloadCsv('/api/exports/report.csv', { from, to, regime, accountIds: accountId || undefined }, workspace.workspaceId)
    .catch((e: Error) => toast.show({ message: e.message, tone: 'error' }));

  return (
    <>
      <PageHeader title="Relatórios" subtitle={period} actions={<button type="button" className="secondary" onClick={() => void exportCsv()}>Exportar CSV</button>} />
      <form className="filters" onSubmit={(e) => e.preventDefault()} aria-label="Filtros do relatório">
        <div className="filter"><label htmlFor="rp-from">De</label><DatePicker id="rp-from" value={from} max={to} onChange={(v) => v && setFrom(v)} clearable={false} /></div>
        <div className="filter"><label htmlFor="rp-to">Até</label><DatePicker id="rp-to" value={to} min={from} onChange={(v) => v && setTo(v)} clearable={false} /></div>
        <div className="filter"><label htmlFor="rp-regime">Regime</label>
          <Select id="rp-regime" value={regime} onChange={(v) => setRegime(v as ReportRegime)}
            options={[{ value: 'CASH', label: 'Caixa (data do pagamento)' }, { value: 'COMPETENCE', label: 'Competência (mês do fato)' }]} />
        </div>
        <div className="filter"><label htmlFor="rp-account">Conta</label>
          <Select id="rp-account" value={accountId} onChange={setAccountId} options={[{ value: '', label: 'Todas' }, ...nodesOf(accounts.data?.accounts).map((a) => ({ value: a.id, label: a.name }))]} />
        </div>
      </form>
      <div className="tabs" role="tablist" aria-label="Relatórios">
        {TABS.map(([k, label]) => (
          <button key={k} type="button" role="tab" id={`tab-${k}`} aria-selected={tab === k} aria-controls={`panel-${k}`} className={tab === k ? 'tab tab--active' : 'tab'} onClick={() => setTab(k)}>{label}</button>
        ))}
      </div>
      <div role="tabpanel" id={`panel-${tab}`} aria-labelledby={`tab-${tab}`}>
        {(tab === 'result' || tab === 'category') && <ResultTab tab={tab} from={from} to={to} regime={regime} accountIds={accountIds} />}
        {tab === 'cashflow' && <CashFlowTab from={from} to={to} accountIds={accountIds} />}
        {tab === 'compare' && <CompareTab from={from} to={to} regime={regime} accountIds={accountIds} />}
      </div>
    </>
  );
}

function ResultTab({ tab, from, to, regime, accountIds }: { tab: 'result' | 'category'; from: string; to: string; regime: ReportRegime; accountIds: string[] | null }) {
  const [level, setLevel] = useState<'ROOT' | 'LEAF'>('ROOT');
  const { data, loading, error, refetch } = useQuery(ReportQuery, { variables: { filter: { from, to, regime, accountIds }, level } });
  const r = data?.financialReport;
  return (
    <DataState loading={loading && !r} error={error} onRetry={() => void refetch()}>
      {r && tab === 'result' && (
        <>
          <section className="tiles">
            <StatTile label="Receitas" value={r.totals.income} currency={r.currency} hint="Σ receitas no período, líquidas de estornos" />
            <StatTile label="Despesas" value={r.totals.expenses} currency={r.currency} hint="Σ despesas no período, líquidas de estornos" />
            <StatTile label="Resultado" value={r.totals.result} currency={r.currency} flow hint="Receitas − Despesas (transferências não entram)" />
          </section>
          <GroupedColumns title="Receitas e despesas por mês" currency={r.currency}
            series={[{ key: 'income', label: 'Receitas', color: 'series-1' }, { key: 'expenses', label: 'Despesas', color: 'series-2' }]}
            groups={r.monthly.map((m) => ({ label: monthLabel(m.year, m.month), note: m.partial ? '*' : undefined, values: { income: m.income, expenses: m.expenses } }))} />
          <div className="table-wrap">
            <table className="table">
              <caption>Resultado mensal</caption>
              <thead><tr><th scope="col">Mês</th><th scope="col" className="num">Receitas</th><th scope="col" className="num">Despesas</th><th scope="col" className="num">Resultado</th></tr></thead>
              <tbody>
                {r.monthly.map((m) => (
                  <tr key={`${m.year}-${m.month}`}>
                    <th scope="row">{monthLabel(m.year, m.month)}{m.partial && ' (parcial)'}</th>
                    <td className="num"><Money value={m.income} currency={r.currency} neutral /></td>
                    <td className="num"><Money value={m.expenses} currency={r.currency} neutral /></td>
                    <td className="num"><Money value={m.result} currency={r.currency} signed flow /></td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </>
      )}
      {r && tab === 'category' && (
        <>
          <div className="inline"><label htmlFor="rp-level">Nível</label>
            <Select id="rp-level" value={level} onChange={(v) => setLevel(v as 'ROOT' | 'LEAF')} options={[{ value: 'ROOT', label: 'Categorias' }, { value: 'LEAF', label: 'Subcategorias' }]} />
          </div>
          <div className="grid-2">
            <BarList title="Despesas por categoria" currency={r.currency} items={r.byCategory.expenses.map((c) => ({ key: c.categoryId, label: c.name, amount: c.amount, percentage: c.percentage }))} />
            <BarList title="Receitas por categoria" currency={r.currency} items={r.byCategory.income.map((c) => ({ key: c.categoryId, label: c.name, amount: c.amount, percentage: c.percentage }))} />
          </div>
          {r.byCategory.nonPositive.length > 0 && (
            <p className="muted small">Categorias com saldo líquido invertido (estornos maiores que lançamentos): {r.byCategory.nonPositive.map((c) => c.name).join(', ')}.</p>
          )}
        </>
      )}
    </DataState>
  );
}

function CashFlowTab({ from, to, accountIds }: { from: string; to: string; accountIds: string[] | null }) {
  const [granularity, setGranularity] = useState<Granularity>('MONTH');
  const { data, loading, error, refetch } = useQuery(CashFlowQuery, { variables: { from, to, granularity, accountIds } });
  const c = data?.cashFlow;
  return (
    <>
      <div className="inline"><label htmlFor="rp-gran">Agrupar por</label>
        <Select id="rp-gran" value={granularity} onChange={(v) => setGranularity(v as Granularity)} options={[{ value: 'DAY', label: 'Dia' }, { value: 'WEEK', label: 'Semana' }, { value: 'MONTH', label: 'Mês' }]} />
      </div>
      <DataState loading={loading && !c} error={error} onRetry={() => void refetch()}>
        {c && (
          <>
            <GroupedColumns title="Entradas e saídas" currency={c.currency}
              series={[{ key: 'in', label: 'Entradas', color: 'series-1' }, { key: 'out', label: 'Saídas', color: 'series-2' }]}
              groups={c.buckets.map((b) => ({
                label: granularity === 'MONTH' ? monthLabel(Number(b.start.slice(0, 4)), Number(b.start.slice(5, 7))) : formatDate(b.start).slice(0, 5),
                note: b.isProjected ? '†' : undefined,
                muted: b.isProjected,
                values: { in: new Big(b.inflows).plus(b.projectedInflows).toFixed(2), out: new Big(b.outflows).plus(b.projectedOutflows).abs().toFixed(2) },
              }))} />
            <p className="muted small">† inclui movimentações previstas (projeção). Saldos projetados consideram vencidas ainda não pagas.</p>
            <div className="table-wrap">
              <table className="table">
                <caption>Fluxo de caixa</caption>
                <thead><tr><th scope="col">Período</th><th scope="col" className="num">Saldo inicial</th><th scope="col" className="num">Entradas</th><th scope="col" className="num">Saídas</th><th scope="col" className="num">Saldo final</th><th scope="col" className="num">Saldo projetado</th></tr></thead>
                <tbody>
                  {c.buckets.map((b) => (
                    <tr key={b.start} className={b.isProjected ? 'row--planned' : ''}>
                      <th scope="row">{formatDate(b.start)}–{formatDate(b.end)}</th>
                      <td className="num"><Money value={b.openingBalance} currency={c.currency} /></td>
                      <td className="num"><Money value={b.inflows} currency={c.currency} />{new Big(b.projectedInflows).gt(0) && <span className="muted small"> + <Money value={b.projectedInflows} currency={c.currency} /> prev.</span>}</td>
                      <td className="num"><Money value={b.outflows} currency={c.currency} />{!new Big(b.projectedOutflows).eq(0) && <span className="muted small"> + <Money value={new Big(b.projectedOutflows).abs().toFixed(2)} currency={c.currency} /> prev.</span>}</td>
                      <td className="num"><Money value={b.closingBalance} currency={c.currency} /></td>
                      <td className="num"><Money value={b.projectedClosingBalance} currency={c.currency} /></td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </>
        )}
      </DataState>
    </>
  );
}

function Delta({ v, currency, invert = false }: { v: { delta: string; deltaPercent?: string | null }; currency: string; invert?: boolean }) {
  const d = new Big(v.delta);
  const good = invert ? d.lt(0) : d.gt(0);
  return (
    <span className={d.eq(0) ? '' : good ? 'money--in' : 'money--out'}>
      <Money value={v.delta} currency={currency} signed />
      <span className="small"> ({v.deltaPercent == null ? 'n/d' : `${new Big(v.deltaPercent).gt(0) ? '+' : ''}${new Big(v.deltaPercent).toFixed(1).replace('.', ',')}%`})</span>
    </span>
  );
}

function CompareTab({ from, to, regime, accountIds }: { from: string; to: string; regime: ReportRegime; accountIds: string[] | null }) {
  const { workspace } = useWorkspace();
  const months = (Number(to.slice(0, 4)) - Number(from.slice(0, 4))) * 12 + Number(to.slice(5, 7)) - Number(from.slice(5, 7)) + 1;
  const [aFrom, setAFrom] = useState(monthStart(addMonths(from, -months)));
  const [aTo, setATo] = useState(monthEnd(addMonths(from, -1)));
  const { data, loading, error, refetch } = useQuery(CompareQuery, { variables: { aFrom, aTo, bFrom: from, bTo: to, regime, accountIds } });
  const c = data?.periodComparison;
  const cur = workspace.currency;
  return (
    <>
      <form className="filters" onSubmit={(e) => e.preventDefault()} aria-label="Período base">
        <span>Comparar {formatDate(from)}–{formatDate(to)} (B) com:</span>
        <div className="filter"><label htmlFor="cmp-from">De</label><DatePicker id="cmp-from" value={aFrom} max={aTo} onChange={(v) => v && setAFrom(v)} clearable={false} /></div>
        <div className="filter"><label htmlFor="cmp-to">Até</label><DatePicker id="cmp-to" value={aTo} min={aFrom} onChange={(v) => v && setATo(v)} clearable={false} /></div>
      </form>
      <DataState loading={loading && !c} error={error} onRetry={() => void refetch()}>
        {c && (
          <div className="table-wrap">
            <table className="table">
              <caption>Período A ({formatDate(aFrom)}–{formatDate(aTo)}) × período B ({formatDate(from)}–{formatDate(to)})</caption>
              <thead><tr><th scope="col">Indicador</th><th scope="col" className="num">A</th><th scope="col" className="num">B</th><th scope="col" className="num">Variação</th></tr></thead>
              <tbody>
                {([['Receitas', c.income, false], ['Despesas', c.expenses, true], ['Resultado', c.result, false]] as const).map(([label, v, inv]) => (
                  <tr key={label}>
                    <th scope="row">{label}</th>
                    <td className="num"><Money value={v.a} currency={cur} neutral={label !== 'Resultado'} /></td>
                    <td className="num"><Money value={v.b} currency={cur} neutral={label !== 'Resultado'} /></td>
                    <td className="num"><Delta v={v} currency={cur} invert={inv} /></td>
                  </tr>
                ))}
                {c.byCategory.map((x) => (
                  <tr key={x.categoryId} className="row--sub">
                    <th scope="row">{x.name} <span className="muted small">({x.kind === 'INCOME' ? 'receita' : 'despesa'})</span></th>
                    <td className="num"><Money value={x.values.a} currency={cur} neutral /></td>
                    <td className="num"><Money value={x.values.b} currency={cur} neutral /></td>
                    <td className="num"><Delta v={x.values} currency={cur} invert={x.kind === 'EXPENSE'} /></td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </DataState>
    </>
  );
}
