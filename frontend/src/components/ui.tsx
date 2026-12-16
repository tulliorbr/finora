import { type ReactNode } from 'react';
import * as RD from '@radix-ui/react-dialog';
import { X } from 'lucide-react';
import { formatMoney, sign, type DecimalString } from '../lib/money';
import { t, type StatusKey } from '../i18n/pt-BR';
import { errorCode, errorMessage } from '../apollo/client';

/** UI-01 / NFR-UX-03: sign, icon and text label — color is reinforcement only. */
export function Money({ value, currency = 'BRL', signed = false, flow = false, neutral = false, className = '' }: {
  /** neutral: a magnitude (income total, expense total, transfer amount), not a balance or a result: no in/out color. */
  value: DecimalString; currency?: string; signed?: boolean; flow?: boolean; neutral?: boolean; className?: string;
}) {
  const s = sign(value);
  const dir = neutral ? 'neutral' : s > 0 ? 'in' : s < 0 ? 'out' : 'zero';
  return (
    <span className={`money money--${dir} ${className}`}>
      {flow && s !== 0 && (
        <span aria-hidden="true" className="money__icon">{s > 0 ? '▲' : '▼'}</span>
      )}
      <span className="tabular">{formatMoney(value, currency, { signed })}</span>
      {flow && s !== 0 && <span className="sr-only"> ({s > 0 ? t.common.inflow : t.common.outflow})</span>}
    </span>
  );
}

const STATUS_ICON: Record<StatusKey, string> = {
  PLANNED: '◷', OVERDUE: '!', SETTLED: '✓', PARTIALLY_REVERSED: '↺', REVERSED: '↺', CANCELLED: '✕',
};

/** UI-02 / NFR-UX-06: status with label and icon; overdue highlighted. */
export function StatusBadge({ status, overdue = false }: { status: string; overdue?: boolean }) {
  const key = (overdue && status === 'PLANNED' ? 'OVERDUE' : status) as StatusKey;
  return (
    <span className={`badge badge--${key.toLowerCase()}`}>
      <span aria-hidden="true">{STATUS_ICON[key]}</span> {t.status[key]}
    </span>
  );
}

/** NFR-UX-04: loading, empty and error states for every data screen. */
export function DataState({ loading, error, empty, onRetry, children, emptyText = t.common.empty, emptyAction }: {
  loading: boolean; error?: unknown; empty?: boolean; onRetry?: () => void; children: ReactNode; emptyText?: string; emptyAction?: ReactNode;
}) {
  if (error) {
    return (
      <div role="alert" className="state state--error">
        <p>{errorMessage(error)}</p>
        {errorCode(error) && <p className="muted small">Código: {errorCode(error)}</p>}
        {onRetry && <button type="button" onClick={onRetry}>{t.common.retry}</button>}
      </div>
    );
  }
  if (loading) return <div className="state" role="status" aria-live="polite"><span className="spinner" aria-hidden="true" /> {t.common.loading}</div>;
  if (empty) return <div className="state state--empty"><p>{emptyText}</p>{emptyAction}</div>;
  return <>{children}</>;
}

/** Modal dialog (Radix): focus trap, Esc and outside click close it, and nested popovers/listboxes stack correctly. */
export function Dialog({ open, title, onClose, children, wide = false, description }: { open: boolean; title: string; onClose: () => void; children: ReactNode; wide?: boolean; description?: string }) {
  return (
    <RD.Root open={open} onOpenChange={(o) => { if (!o) onClose(); }}>
      <RD.Portal>
        <RD.Overlay className="dialog__overlay" />
        <RD.Content className={`dialog ${wide ? 'dialog--wide' : ''}`} {...(description ? {} : { 'aria-describedby': undefined })}>
          <header className="dialog__header">
            <RD.Title asChild><h2>{title}</h2></RD.Title>
            <RD.Close asChild>
              <button type="button" className="icon-button" aria-label={t.common.close}><X size={18} aria-hidden="true" /></button>
            </RD.Close>
          </header>
          {description && <RD.Description className="muted small dialog__description">{description}</RD.Description>}
          <div className="dialog__body">{children}</div>
        </RD.Content>
      </RD.Portal>
    </RD.Root>
  );
}

export function Field({ label, error, hint, children, htmlFor }: { label: string; error?: string; hint?: string; children: ReactNode; htmlFor: string }) {
  return (
    <div className={`field ${error ? 'field--error' : ''}`}>
      <label htmlFor={htmlFor}>{label}</label>
      {children}
      {hint && !error && <p className="field__hint" id={`${htmlFor}-hint`}>{hint}</p>}
      {error && <p className="field__error" id={`${htmlFor}-error`} role="alert">{error}</p>}
    </div>
  );
}

export function PageHeader({ title, subtitle, actions }: { title: string; subtitle?: ReactNode; actions?: ReactNode }) {
  return (
    <header className="page-header">
      <div>
        <h1>{title}</h1>
        {subtitle && <p className="muted">{subtitle}</p>}
      </div>
      {actions && <div className="page-header__actions">{actions}</div>}
    </header>
  );
}
