import { useId, useState } from 'react';
import * as Popover from '@radix-ui/react-popover';
import { DayPicker } from 'react-day-picker';
import { ptBR } from 'react-day-picker/locale/pt-BR';
import 'react-day-picker/style.css';
import { CalendarDays, ChevronLeft, ChevronRight, X } from 'lucide-react';
import { formatDate, parseDateInput, type LocalDate } from '../lib/dates';

/* -------------------------------------------------------------- DatePicker */

/** Progressive dd/mm/aaaa mask; an ISO date pasted as a whole is accepted too. */
export function maskDate(raw: string): string {
  if (/^\d{4}-\d{2}-\d{2}$/.test(raw.trim())) return formatDate(raw.trim());
  const d = raw.replace(/\D/g, '').slice(0, 8);
  if (d.length <= 2) return d;
  if (d.length <= 4) return `${d.slice(0, 2)}/${d.slice(2)}`;
  return `${d.slice(0, 2)}/${d.slice(2, 4)}/${d.slice(4)}`;
}

const toDate = (iso: LocalDate) => {
  const [y, m, d] = iso.split('-').map(Number) as [number, number, number];
  return new Date(y, m - 1, d);
};
const toIso = (d: Date): LocalDate => `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;

/**
 * Date field: typed input with a dd/mm/aaaa mask plus a calendar popover (react-day-picker, pt-BR).
 * Value in and out is an ISO LocalDate ("" when empty). The input keeps the label, so getByLabel() fills it.
 */
export function DatePicker({
  id, value, onChange, min, max, invalid, disabled, ariaDescribedBy, ariaLabel, clearable = true, onBlur,
}: {
  id?: string; value: LocalDate | ''; onChange: (value: LocalDate | '') => void; min?: LocalDate; max?: LocalDate;
  invalid?: boolean; disabled?: boolean; ariaDescribedBy?: string; ariaLabel?: string; clearable?: boolean; onBlur?: () => void;
}) {
  const [text, setText] = useState(value ? formatDate(value) : '');
  const [open, setOpen] = useState(false);
  const fallbackId = useId();
  const inputId = id ?? fallbackId;
  // Re-sync the typed text when the value changes from outside (derived state, no effect).
  const [synced, setSynced] = useState(value);
  if (synced !== value) {
    setSynced(value);
    setText(value ? formatDate(value) : '');
  }

  const commit = (raw: string) => {
    const masked = maskDate(raw);
    setText(masked);
    if (masked === '') onChange('');
    else if (masked.length === 10) {
      const iso = parseDateInput(masked);
      if (iso) onChange(iso);
    }
  };

  return (
    <Popover.Root open={open} onOpenChange={setOpen}>
      <Popover.Anchor className={`datepicker ${clearable && value ? 'datepicker--clearable' : ''}`}>
          <input
            id={inputId} type="text" inputMode="numeric" autoComplete="off" placeholder="dd/mm/aaaa" maxLength={10}
            value={text} disabled={disabled} aria-invalid={invalid || undefined} aria-describedby={ariaDescribedBy} aria-label={ariaLabel}
            onChange={(e) => commit(e.target.value)}
            onBlur={() => { if (text && !parseDateInput(text)) setText(value ? formatDate(value) : ''); onBlur?.(); }}
          />
        {clearable && value && !disabled && (
          <button type="button" className="datepicker__clear" aria-label="Limpar data" onClick={() => onChange('')}><X size={14} aria-hidden="true" /></button>
        )}
        <Popover.Trigger asChild>
          <button type="button" className="datepicker__button" aria-label="Abrir calendário" disabled={disabled}>
            <CalendarDays size={18} aria-hidden="true" />
          </button>
        </Popover.Trigger>
      </Popover.Anchor>
      <Popover.Portal>
        <Popover.Content className="popover calendar" align="start" sideOffset={6} collisionPadding={8}>
          <DayPicker
            mode="single" locale={ptBR} weekStartsOn={0} showOutsideDays fixedWeeks
            selected={value ? toDate(value) : undefined}
            defaultMonth={value ? toDate(value) : undefined}
            disabled={[...(min ? [{ before: toDate(min) }] : []), ...(max ? [{ after: toDate(max) }] : [])]}
            onSelect={(d) => { if (d) { onChange(toIso(d)); setOpen(false); } }}
            components={{ Chevron: ({ orientation }) => (orientation === 'left' ? <ChevronLeft size={18} /> : <ChevronRight size={18} />) }}
          />
          <div className="calendar__footer">
            <button type="button" className="link-button" onClick={() => { onChange(toIso(new Date())); setOpen(false); }}>Hoje</button>
          </div>
        </Popover.Content>
      </Popover.Portal>
    </Popover.Root>
  );
}
