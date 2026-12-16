import { useForm, useWatch } from 'react-hook-form';
import { zodResolver } from '@hookform/resolvers/zod';
import { z } from 'zod';
import { Link, useNavigate, useSearchParams } from 'react-router';
import { forwardRef, useState, type InputHTMLAttributes, type ReactNode } from 'react';
import { ArrowLeft, Check, Circle, Eye, EyeOff } from 'lucide-react';
import { useAuth } from '../auth/session';
import { Field } from '../components/ui';
import { Logo } from '../components/Logo';
import { ApiError } from '../lib/rest';
import { PASSWORD_MAX, PASSWORD_RULES, passwordStrength, unmetRules } from '../lib/password';

/** Split layout shared by sign-in and sign-up: brand panel + form. */
function AuthLayout({ title, subtitle, children, aside }: { title: string; subtitle: string; children: ReactNode; aside: ReactNode }) {
  return (
    <div className="auth">
      <a className="skip-link" href="#main">Pular para o conteúdo</a>
      <aside className="auth__panel" aria-label="Sobre o Finora">
        <Link to="/" className="auth__brand" aria-label="Finora — página inicial"><Logo /></Link>
        <div className="auth__pitch">{aside}</div>
        <p className="auth__foot">Todos os dados de exemplo são simulados.</p>
      </aside>
      <main className="auth__main" id="main">
        <div className="auth__box">
          <Link to="/" className="auth__back"><ArrowLeft size={16} aria-hidden="true" /> Voltar ao início</Link>
          <div className="auth__mobile-brand"><Logo /></div>
          <h1>{title}</h1>
          <p className="muted">{subtitle}</p>
          {children}
        </div>
      </main>
    </div>
  );
}

/** Password input with a show/hide toggle. The label stays on the input. */
const PasswordInput = forwardRef<HTMLInputElement, InputHTMLAttributes<HTMLInputElement>>(function PasswordInput(props, ref) {
  const [visible, setVisible] = useState(false);
  return (
    <div className="input-affix">
      <input ref={ref} {...props} type={visible ? 'text' : 'password'} />
      <button type="button" className="input-affix__button" aria-pressed={visible} onClick={() => setVisible((v) => !v)}>
        {visible ? <EyeOff size={18} aria-hidden="true" /> : <Eye size={18} aria-hidden="true" />}
        <span className="sr-only">{visible ? 'Ocultar senha' : 'Mostrar senha'}</span>
      </button>
    </div>
  );
});

const loginSchema = z.object({
  email: z.string().trim().email('Informe um e-mail válido.'),
  password: z.string().min(1, 'Informe a senha.'),
  rememberMe: z.boolean(),
});

export function LoginPage() {
  const { login } = useAuth();
  const [params] = useSearchParams();
  const navigate = useNavigate();
  const [error, setError] = useState<string | null>(null);
  const { register, handleSubmit, formState } = useForm({ resolver: zodResolver(loginSchema), defaultValues: { email: '', password: '', rememberMe: false } });
  const onSubmit = handleSubmit(async (v) => {
    setError(null);
    try {
      await login(v.email, v.password, v.rememberMe);
      navigate(params.get('next') ?? '/', { replace: true });
    } catch (e) {
      setError(e instanceof ApiError && e.code === 'AUTH_LOCKED_OUT'
        ? 'Muitas tentativas. Aguarde 15 minutos e tente novamente.'
        : e instanceof ApiError ? e.message : 'Não foi possível entrar.');
    }
  });
  return (
    <AuthLayout
      title="Entrar"
      subtitle="Bem-vindo de volta. Acesse seu painel financeiro."
      aside={<>
        <h2>Seu mês inteiro em uma tela.</h2>
        <p>Saldo consolidado, contas a pagar, recorrências e relatórios, com cada centavo conferido por um razão de partidas dobradas.</p>
      </>}
    >
      <form className="auth__form" onSubmit={onSubmit} noValidate aria-label="Entrar">
        {error && <p role="alert" className="alert alert--error">{error}</p>}
        <Field label="E-mail" htmlFor="email" error={formState.errors.email?.message}>
          <input id="email" type="email" autoComplete="username" placeholder="voce@exemplo.com" {...register('email')} aria-invalid={!!formState.errors.email} />
        </Field>
        <Field label="Senha" htmlFor="password" error={formState.errors.password?.message}>
          <PasswordInput id="password" autoComplete="current-password" {...register('password')} aria-invalid={!!formState.errors.password} />
        </Field>
        <label className="checkbox"><input type="checkbox" {...register('rememberMe')} /> Manter conectado neste dispositivo</label>
        <button type="submit" className="button--block" disabled={formState.isSubmitting}>{formState.isSubmitting ? 'Entrando…' : 'Entrar'}</button>
        <p className="auth__switch">Não tem conta? <Link to="/register">Criar conta</Link></p>
      </form>
    </AuthLayout>
  );
}

const registerSchema = z.object({
  displayName: z.string().trim().min(1, 'Informe seu nome.').max(100, 'Use até 100 caracteres.'),
  email: z.string().trim().email('Informe um e-mail válido.'),
  password: z.string().max(PASSWORD_MAX, `Use até ${PASSWORD_MAX} caracteres.`),
  confirmPassword: z.string(),
}).superRefine((v, ctx) => {
  const unmet = unmetRules(v.password);
  if (unmet.length > 0) ctx.addIssue({ code: 'custom', path: ['password'], message: `A senha ainda precisa de: ${unmet.map((r) => r.label.toLowerCase()).join(', ')}.` });
  if (!v.confirmPassword) ctx.addIssue({ code: 'custom', path: ['confirmPassword'], message: 'Confirme a senha.' });
  else if (v.confirmPassword !== v.password) ctx.addIssue({ code: 'custom', path: ['confirmPassword'], message: 'As senhas não coincidem.' });
});

const STRENGTH = ['', 'Fraca', 'Razoável', 'Boa', 'Forte'] as const;

export function RegisterPage() {
  const { register: signUp } = useAuth();
  const navigate = useNavigate();
  const [error, setError] = useState<string | null>(null);
  const { register, handleSubmit, formState, control } = useForm({
    resolver: zodResolver(registerSchema),
    defaultValues: { displayName: '', email: '', password: '', confirmPassword: '' },
  });
  const password = useWatch({ control, name: 'password' }) ?? '';
  const confirm = useWatch({ control, name: 'confirmPassword' }) ?? '';
  const strength = passwordStrength(password);
  const onSubmit = handleSubmit(async (v) => {
    setError(null);
    try {
      await signUp(v.displayName, v.email, v.password);
      navigate('/accounts?welcome=1', { replace: true });
    } catch (e) {
      setError(e instanceof ApiError ? e.message : 'Não foi possível criar a conta.');
    }
  });
  return (
    <AuthLayout
      title="Criar conta"
      subtitle="Leva menos de um minuto. Seu workspace pessoal é criado na hora."
      aside={<>
        <h2>Comece a organizar hoje.</h2>
        <ul className="auth__benefits">
          <li><Check size={18} aria-hidden="true" /> Contas, cartões e carteira num só lugar</li>
          <li><Check size={18} aria-hidden="true" /> Contas a pagar com saldo projetado</li>
          <li><Check size={18} aria-hidden="true" /> Importação de extratos CSV</li>
          <li><Check size={18} aria-hidden="true" /> Relatórios por categoria e período</li>
        </ul>
      </>}
    >
      <form className="auth__form" onSubmit={onSubmit} noValidate aria-label="Criar conta">
        {error && <p role="alert" className="alert alert--error">{error}</p>}
        <Field label="Nome" htmlFor="displayName" error={formState.errors.displayName?.message}>
          <input id="displayName" autoComplete="name" placeholder="Como devemos te chamar?" {...register('displayName')} aria-invalid={!!formState.errors.displayName} />
        </Field>
        <Field label="E-mail" htmlFor="email" error={formState.errors.email?.message}>
          <input id="email" type="email" autoComplete="email" placeholder="voce@exemplo.com" {...register('email')} aria-invalid={!!formState.errors.email} />
        </Field>
        <Field label="Senha" htmlFor="password" error={formState.errors.password?.message}>
          <PasswordInput id="password" autoComplete="new-password" aria-describedby="password-rules" {...register('password')} aria-invalid={!!formState.errors.password} />
        </Field>
        <div className="password-meter" data-strength={strength} aria-hidden={password ? undefined : true}>
          <div className="password-meter__bars"><span /><span /><span /><span /></div>
          {password && <span className="password-meter__label">Força: {STRENGTH[strength]}</span>}
        </div>
        <ul className="password-rules" id="password-rules" aria-label="Requisitos da senha">
          {PASSWORD_RULES.map((r) => {
            const ok = r.test(password);
            return (
              <li key={r.id} className={ok ? 'is-ok' : ''}>
                {ok ? <Check size={14} aria-hidden="true" /> : <Circle size={14} aria-hidden="true" />}
                <span>{r.label}</span><span className="sr-only">{ok ? ' (atendido)' : ' (pendente)'}</span>
              </li>
            );
          })}
        </ul>
        <Field label="Confirmar senha" htmlFor="confirmPassword" error={formState.errors.confirmPassword?.message}>
          <PasswordInput id="confirmPassword" autoComplete="new-password" {...register('confirmPassword')} aria-invalid={!!formState.errors.confirmPassword} />
        </Field>
        {confirm && confirm === password && !formState.errors.confirmPassword && (
          <p className="field__ok" role="status"><Check size={14} aria-hidden="true" /> As senhas coincidem.</p>
        )}
        <button type="submit" className="button--block" disabled={formState.isSubmitting}>{formState.isSubmitting ? 'Criando…' : 'Criar conta'}</button>
        <p className="auth__switch">Já tem conta? <Link to="/login">Entrar</Link></p>
      </form>
    </AuthLayout>
  );
}
