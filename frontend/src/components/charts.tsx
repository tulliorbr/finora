import { useId, useState } from 'react';
import Big from 'big.js';
import { formatMoney, type DecimalString } from '../lib/money';

/**
 * Charts follow the validated default palette (slots 1–2: blue/orange), 2px surface gaps,
 * 4px rounded data-ends, per-mark tooltip, legend for ≥2 series and an always-available table view.
 * Geometry uses ratios only; displayed values stay decimal strings (ADR-0004).
 */

export type Series = { key: string; label: string; color: 'series-1' | 'series-2' | 'series-3' };
export type ColumnGroup = { label: string; note?: string; values: Record<string, DecimalString>; muted?: boolean };

function niceMax(max: Big): Big {
  if (max.lte(0)) return new Big(1);
  const exp = Math.floor(Math.log10(Number(max.toFixed(2))));
  const base = new Big(10).pow(exp);
  for (const m of [1, 2, 2.5, 5, 10]) {
    const candidate = base.times(m);
    if (candidate.gte(max)) return candidate;
  }
  return base.times(10);
}

function compactMoney(v: Big): string {
  const n = Number(v.toFixed(0));
  if (Math.abs(n) >= 1_000_000) return `${(n / 1_000_000).toLocaleString('pt-BR', { maximumFractionDigits: 1 })} mi`;
  if (Math.abs(n) >= 1_000) return `${(n / 1_000).toLocaleString('pt-BR', { maximumFractionDigits: 1 })} mil`;
  return n.toLocaleString('pt-BR');
}

export function GroupedColumns({ title, groups, series, currency = 'BRL' }: { title: string; groups: ColumnGroup[]; series: Series[]; currency?: string }) {
  const [hover, setHover] = useState<{ g: number; s: number } | null>(null);
  const [showTable, setShowTable] = useState(false);
  const id = useId();
  const max = niceMax(groups.reduce((m, g) => series.reduce((mm, s) => { const v = new Big(g.values[s.key] ?? '0').abs(); return v.gt(mm) ? v : mm; }, m), new Big(0)));
  const W = 640, H = 220, padL = 56, padB = 28, padT = 12;
  const plotW = W - padL - 8, plotH = H - padB - padT;
  const groupW = plotW / Math.max(groups.length, 1);
  const barW = Math.min(28, (groupW - 16) / series.length - 2);
  const ticks = [0, 0.5, 1].map((f) => max.times(f));
  const y = (v: Big) => padT + plotH - Number(v.div(max).times(plotH).toFixed(2));
  const active = hover ? { g: groups[hover.g]!, s: series[hover.s]! } : null;

  return (
    <figure className="chart" aria-labelledby={`${id}-t`}>
      <figcaption className="chart__head">
        <span id={`${id}-t`} className="chart__title">{title}</span>
        <ul className="legend" aria-label="Legenda">
          {series.map((s) => <li key={s.key}><span className={`swatch swatch--${s.color}`} aria-hidden="true" />{s.label}</li>)}
        </ul>
        <button type="button" className="link-button small" aria-pressed={showTable} onClick={() => setShowTable((x) => !x)}>
          {showTable ? 'Ver gráfico' : 'Ver tabela'}
        </button>
      </figcaption>
      {showTable ? (
        <ChartTable groups={groups} series={series} currency={currency} />
      ) : (
        <div className="chart__plot">
          <svg viewBox={`0 0 ${W} ${H}`} role="img" aria-label={`${title}. Use "Ver tabela" para os valores.`} onMouseLeave={() => setHover(null)}>
            {ticks.map((t, i) => (
              <g key={i}>
                <line x1={padL} x2={W - 8} y1={y(t)} y2={y(t)} className="grid" />
                <text x={padL - 6} y={y(t) + 4} textAnchor="end" className="axis">{compactMoney(t)}</text>
              </g>
            ))}
            {groups.map((g, gi) => {
              const gx = padL + gi * groupW + (groupW - series.length * (barW + 2)) / 2;
              return (
                <g key={g.label}>
                  {series.map((s, si) => {
                    const v = new Big(g.values[s.key] ?? '0').abs();
                    const top = y(v);
                    const h = Math.max(padT + plotH - top, v.gt(0) ? 2 : 0);
                    const x = gx + si * (barW + 2);
                    const r = Math.min(4, h, barW / 2);
                    // rounded top, square base anchored to the baseline
                    const d = `M${x},${padT + plotH} V${top + r} Q${x},${top} ${x + r},${top} H${x + barW - r} Q${x + barW},${top} ${x + barW},${top + r} V${padT + plotH} Z`;
                    return (
                      <g key={s.key} onMouseEnter={() => setHover({ g: gi, s: si })}>
                        <rect x={gx + si * (barW + 2) - 1} y={padT} width={barW + 2} height={plotH} fill="transparent" />
                        <path d={d} className={`mark mark--${s.color} ${g.muted ? 'mark--muted' : ''} ${hover && (hover.g !== gi || hover.s !== si) ? 'mark--dim' : ''}`} />
                      </g>
                    );
                  })}
                  <text x={padL + gi * groupW + groupW / 2} y={H - 8} textAnchor="middle" className="axis">{g.label}{g.note ?? ''}</text>
                </g>
              );
            })}
            <line x1={padL} x2={W - 8} y1={padT + plotH} y2={padT + plotH} className="baseline" />
          </svg>
          {active && (
            <div className="tooltip" role="status">
              <strong>{active.g.label}{active.g.note ?? ''}</strong>
              <span><span className={`swatch swatch--${active.s.color}`} aria-hidden="true" />{active.s.label}: {formatMoney(active.g.values[active.s.key] ?? '0', currency)}</span>
            </div>
          )}
        </div>
      )}
    </figure>
  );
}

function ChartTable({ groups, series, currency }: { groups: ColumnGroup[]; series: Series[]; currency: string }) {
  return (
    <div className="table-wrap">
      <table className="table">
        <thead><tr><th scope="col">Período</th>{series.map((s) => <th key={s.key} scope="col" className="num">{s.label}</th>)}</tr></thead>
        <tbody>
          {groups.map((g) => (
            <tr key={g.label}><th scope="row">{g.label}{g.note ?? ''}</th>{series.map((s) => <td key={s.key} className="num tabular">{formatMoney(g.values[s.key] ?? '0', currency)}</td>)}</tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}

/** Single-series horizontal bars: one hue, value at the tip, no legend. */
export function BarList({ title, items, currency = 'BRL', emptyText = 'Sem dados no período.' }: {
  title: string; items: { key: string; label: string; amount: DecimalString; percentage?: DecimalString | null }[]; currency?: string; emptyText?: string;
}) {
  const max = items.reduce((m, i) => { const v = new Big(i.amount).abs(); return v.gt(m) ? v : m; }, new Big(0));
  return (
    <figure className="chart">
      <figcaption className="chart__head"><span className="chart__title">{title}</span></figcaption>
      {items.length === 0 ? <p className="muted">{emptyText}</p> : (
        <ul className="barlist">
          {items.map((i) => {
            const pct = max.eq(0) ? 0 : Number(new Big(i.amount).abs().div(max).times(100).toFixed(2));
            return (
              <li key={i.key} title={`${i.label}: ${formatMoney(new Big(i.amount).abs().toFixed(2), currency)}`}>
                <span className="barlist__label">{i.label}</span>
                <span className="barlist__track" aria-hidden="true"><span className="barlist__bar" style={{ width: `${pct}%` }} /></span>
                <span className="barlist__value tabular">
                  {formatMoney(new Big(i.amount).abs().toFixed(2), currency)}
                  {i.percentage != null && <span className="muted"> · {new Big(i.percentage).toFixed(1).replace('.', ',')}%</span>}
                </span>
              </li>
            );
          })}
        </ul>
      )}
    </figure>
  );
}

/** Stat tile: label · value · optional context line. */
export function StatTile({ label, value, currency = 'BRL', context, flow = false, hint }: {
  label: string; value: DecimalString; currency?: string; context?: React.ReactNode; flow?: boolean; hint?: string;
}) {
  const v = new Big(value);
  return (
    <div className="tile">
      <span className="tile__label">
        {label}
        {hint && <abbr className="hint" title={hint} aria-label={`Fórmula: ${hint}`}>ⓘ</abbr>}
      </span>
      <span className={`tile__value ${flow ? (v.gt(0) ? 'money--in' : v.lt(0) ? 'money--out' : '') : ''}`}>
        {flow && v.gt(0) && <span aria-hidden="true" className="money__icon">▲</span>}
        {flow && v.lt(0) && <span aria-hidden="true" className="money__icon">▼</span>}
        {formatMoney(value, currency, { signed: flow })}
      </span>
      {context && <span className="tile__context">{context}</span>}
    </div>
  );
}
