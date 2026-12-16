import { useForm } from 'react-hook-form';
import { zodResolver } from '@hookform/resolvers/zod';
import { z } from 'zod';
import { Link, useNavigate, useSearchParams } from 'react-router';
import { useState } from 'react';
import { useAuth } from '../auth/session';
import { Field } from '../components/ui';
import { ApiError } from '../lib/rest';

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
    <main className="auth" id="main">
      <form className="card auth__card" onSubmit={onSubmit} noValidate aria-labelledby="login-title">
        <h1 id="login-title">◆ Entrar no Finora</h1>
        {error && <p role="alert" className="alert alert--error">{error}</p>}
        <Field label="E-mail" htmlFor="email" error={formState.errors.email?.message}>
          <input id="email" type="email" autoComplete="username" {...register('email')} aria-invalid={!!formState.errors.email} />
        </Field>
        <Field label="Senha" htmlFor="password" error={formState.errors.password?.message}>
          <input id="password" type="password" autoComplete="current-password" {...register('password')} aria-invalid={!!formState.errors.password} />
        </Field>
        <label className="checkbox"><input type="checkbox" {...register('rememberMe')} /> Manter conectado neste dispositivo</label>
        <button type="submit" disabled={formState.isSubmitting}>{formState.isSubmitting ? 'Entrando…' : 'Entrar'}</button>
        <p className="muted small">Não tem conta? <Link to="/register">Criar conta</Link></p>
      </form>
    </main>
  );
}

const registerSchema = z.object({
  displayName: z.string().trim().min(1, 'Informe seu nome.').max(100),
  email: z.string().trim().email('Informe um e-mail válido.'),
  password: z.string().min(12, 'A senha deve ter pelo menos 12 caracteres.').max(128),
});

export function RegisterPage() {
  const { register: signUp } = useAuth();
  const navigate = useNavigate();
  const [error, setError] = useState<string | null>(null);
  const { register, handleSubmit, formState } = useForm({ resolver: zodResolver(registerSchema), defaultValues: { displayName: '', email: '', password: '' } });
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
    <main className="auth" id="main">
      <form className="card auth__card" onSubmit={onSubmit} noValidate aria-labelledby="register-title">
        <h1 id="register-title">◆ Criar conta</h1>
        {error && <p role="alert" className="alert alert--error">{error}</p>}
        <Field label="Nome" htmlFor="displayName" error={formState.errors.displayName?.message}>
          <input id="displayName" autoComplete="name" {...register('displayName')} />
        </Field>
        <Field label="E-mail" htmlFor="email" error={formState.errors.email?.message}>
          <input id="email" type="email" autoComplete="email" {...register('email')} />
        </Field>
        <Field label="Senha" htmlFor="password" hint="De 12 a 128 caracteres. Frases longas são mais seguras." error={formState.errors.password?.message}>
          <input id="password" type="password" autoComplete="new-password" {...register('password')} />
        </Field>
        <button type="submit" disabled={formState.isSubmitting}>{formState.isSubmitting ? 'Criando…' : 'Criar conta'}</button>
        <p className="muted small">Já tem conta? <Link to="/login">Entrar</Link></p>
      </form>
    </main>
  );
}
