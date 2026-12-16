import * as RS from '@radix-ui/react-select';
import { Check, ChevronDown, ChevronUp } from 'lucide-react';

/* ------------------------------------------------------------------ Select */

export type SelectOption = { value: string; label: string; hint?: string };
export type SelectGroup = { label: string; options: SelectOption[] };

// Radix reserves "" for "no value" (placeholder); an explicit empty option ("Todas") gets a sentinel.
const EMPTY = '__empty__';

/**
 * Accessible listbox (Radix Select) styled like the rest of the app — replaces the native <select>.
 * `id` goes on the trigger, so <label htmlFor> names it and getByLabel() finds it.
 */
export function Select({
  id, value, onChange, options = [], groups, placeholder = 'Selecione…', disabled, invalid, ariaLabel, ariaDescribedBy, className = '', onBlur,
}: {
  id?: string; value: string; onChange: (value: string) => void; options?: SelectOption[]; groups?: SelectGroup[]; placeholder?: string;
  disabled?: boolean; invalid?: boolean; ariaLabel?: string; ariaDescribedBy?: string; className?: string; onBlur?: () => void;
}) {
  const all = [...options, ...(groups ?? []).flatMap((g) => g.options)];
  const hasEmpty = all.some((o) => o.value === '');
  const toRadix = (v: string) => (v === '' ? (hasEmpty ? EMPTY : '') : v);
  const item = (o: SelectOption) => (
    <RS.Item key={o.value || EMPTY} value={toRadix(o.value)} className="select__item">
      <RS.ItemText>{o.label}</RS.ItemText>
      {o.hint && <span className="select__hint">{o.hint}</span>}
      <RS.ItemIndicator className="select__check"><Check size={16} aria-hidden="true" /></RS.ItemIndicator>
    </RS.Item>
  );
  return (
    <RS.Root value={toRadix(value)} onValueChange={(v) => onChange(v === EMPTY ? '' : v)} disabled={disabled} onOpenChange={(open) => { if (!open) onBlur?.(); }}>
      <RS.Trigger id={id} className={`select__trigger ${className}`} aria-invalid={invalid || undefined} aria-label={ariaLabel} aria-describedby={ariaDescribedBy}>
        <RS.Value placeholder={placeholder} />
        <RS.Icon className="select__icon"><ChevronDown size={16} aria-hidden="true" /></RS.Icon>
      </RS.Trigger>
      <RS.Portal>
        <RS.Content className="select__content" position="popper" sideOffset={6} collisionPadding={8}>
          <RS.ScrollUpButton className="select__scroll"><ChevronUp size={16} /></RS.ScrollUpButton>
          <RS.Viewport className="select__viewport">
            {options.map(item)}
            {groups?.map((g) => (
              <RS.Group key={g.label}>
                <RS.Label className="select__group">{g.label}</RS.Label>
                {g.options.map(item)}
              </RS.Group>
            ))}
          </RS.Viewport>
          <RS.ScrollDownButton className="select__scroll"><ChevronDown size={16} /></RS.ScrollDownButton>
        </RS.Content>
      </RS.Portal>
    </RS.Root>
  );
}
