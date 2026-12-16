import { Select, type SelectGroup, type SelectOption } from '../components/controls';

export type CategoryOption = { id: string; name: string; kind: string; parentId?: string | null; status: string };

/** Two-level category picker grouped by parent (SPEC-008). */
export function CategorySelect({ categories, kind, id, value, onChange, onBlur, invalid, disabled, ariaLabel }: {
  categories: CategoryOption[]; kind: 'INCOME' | 'EXPENSE'; id?: string; value: string; onChange: (id: string) => void; onBlur?: () => void; invalid?: boolean;
  disabled?: boolean; ariaLabel?: string;
}) {
  const active = categories.filter((c) => c.kind === kind && c.status === 'ACTIVE');
  const roots = active.filter((c) => !c.parentId);
  const options: SelectOption[] = [];
  const groups: SelectGroup[] = [];
  for (const r of roots) {
    const children = active.filter((c) => c.parentId === r.id);
    if (children.length === 0) options.push({ value: r.id, label: r.name });
    else groups.push({ label: r.name, options: [{ value: r.id, label: `${r.name} (geral)` }, ...children.map((c) => ({ value: c.id, label: c.name }))] });
  }
  return <Select id={id} value={value} onChange={onChange} onBlur={onBlur} invalid={invalid} disabled={disabled} ariaLabel={ariaLabel} options={options} groups={groups} />;
}
