import { forwardRef, type SelectHTMLAttributes } from 'react';

export type CategoryOption = { id: string; name: string; kind: string; parentId?: string | null; status: string };

/** Two-level category picker grouped by parent (SPEC-008). */
export const CategorySelect = forwardRef<HTMLSelectElement, SelectHTMLAttributes<HTMLSelectElement> & { categories: CategoryOption[]; kind: 'INCOME' | 'EXPENSE' }>(
  function CategorySelect({ categories, kind, ...rest }, ref) {
    const active = categories.filter((c) => c.kind === kind && c.status === 'ACTIVE');
    const roots = active.filter((c) => !c.parentId);
    return (
      <select ref={ref} {...rest}>
        <option value="">Selecione…</option>
        {roots.map((r) => {
          const children = active.filter((c) => c.parentId === r.id);
          return children.length === 0 ? (
            <option key={r.id} value={r.id}>{r.name}</option>
          ) : (
            <optgroup key={r.id} label={r.name}>
              <option value={r.id}>{r.name} (geral)</option>
              {children.map((c) => <option key={c.id} value={c.id}>{c.name}</option>)}
            </optgroup>
          );
        })}
      </select>
    );
  },
);
