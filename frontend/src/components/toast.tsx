import { createContext, use, useCallback, useMemo, useState, type ReactNode } from 'react';

type Toast = { id: number; message: string; action?: { label: string; run: () => void | Promise<void> }; tone?: 'info' | 'error' };

const ToastContext = createContext<{ show: (t: Omit<Toast, 'id'>) => void } | null>(null);

let seq = 0;

export function ToastProvider({ children }: { children: ReactNode }) {
  const [toasts, setToasts] = useState<Toast[]>([]);
  const dismiss = useCallback((id: number) => setToasts((all) => all.filter((x) => x.id !== id)), []);
  const show = useCallback((toast: Omit<Toast, 'id'>) => {
    const id = ++seq;
    setToasts((all) => [...all.slice(-2), { ...toast, id }]);
    window.setTimeout(() => dismiss(id), toast.action ? 10000 : 5000);
  }, [dismiss]);
  const value = useMemo(() => ({ show }), [show]);
  return (
    <ToastContext value={value}>
      {children}
      <div className="toasts" role="status" aria-live="polite">
        {toasts.map((x) => (
          <div key={x.id} className={`toast ${x.tone === 'error' ? 'toast--error' : ''}`}>
            <span>{x.message}</span>
            {x.action && (
              <button type="button" className="link-button" onClick={async () => { dismiss(x.id); await x.action!.run(); }}>
                {x.action.label}
              </button>
            )}
            <button type="button" className="icon-button" aria-label="Fechar aviso" onClick={() => dismiss(x.id)}>✕</button>
          </div>
        ))}
      </div>
    </ToastContext>
  );
}

export function useToast() {
  const ctx = use(ToastContext);
  if (!ctx) throw new Error('useToast outside ToastProvider');
  return ctx;
}
