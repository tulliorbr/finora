import { useId } from 'react';

/** Finora mark: two stacked bars forming an "F" over a rising baseline — ledger + growth. */
export function Logo({ size = 28, withName = true }: { size?: number; withName?: boolean }) {
  const gradient = `finora-g${useId().replace(/:/g, '')}`; // unique per instance: a hidden copy must not own the gradient
  return (
    <span className="logo">
      <svg width={size} height={size} viewBox="0 0 32 32" aria-hidden="true" focusable="false">
        <defs>
          <linearGradient id={gradient} x1="0" y1="0" x2="1" y2="1">
            <stop offset="0" stopColor="var(--brand-1)" />
            <stop offset="1" stopColor="var(--brand-2)" />
          </linearGradient>
        </defs>
        <rect width="32" height="32" rx="9" fill={`url(#${gradient})`} />
        <path d="M10 23V9.5h12" stroke="#fff" strokeWidth="3" strokeLinecap="round" strokeLinejoin="round" fill="none" />
        <path d="M10 16h8" stroke="#fff" strokeWidth="3" strokeLinecap="round" fill="none" />
        <circle cx="22.5" cy="21.5" r="2.25" fill="#fff" />
      </svg>
      {withName && <span className="logo__name">Finora</span>}
    </span>
  );
}
