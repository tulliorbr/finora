import { screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { render } from '@testing-library/react';
import { MemoryRouter } from 'react-router';
import { describe, expect, it, vi } from 'vitest';
import { RegisterPage } from './AuthPages';
import { expectNoAxeViolations } from '../test/render';

const signUp = vi.fn();
vi.mock('../auth/session', () => ({ useAuth: () => ({ register: signUp }) }));
const renderPage = () => render(<MemoryRouter initialEntries={['/register']}><RegisterPage /></MemoryRouter>);

describe('RegisterPage (BR-016-01)', () => {
  it('shows the live checklist, requires every rule and a matching confirmation', async () => {
    const user = userEvent.setup();
    const { container } = renderPage();
    await user.type(screen.getByLabelText('Nome'), 'Pessoa Simulada');
    await user.type(screen.getByLabelText('E-mail'), 'pessoa@exemplo.test');
    await user.type(screen.getByLabelText('Senha', { exact: true }), 'Orcamento2026');
    expect(screen.getByText('Um número').closest('li')).toHaveClass('is-ok');
    expect(screen.getByText(/Um símbolo/).closest('li')).not.toHaveClass('is-ok');
    await user.type(screen.getByLabelText('Confirmar senha'), 'Orcamento');
    await user.click(screen.getByRole('button', { name: 'Criar conta' }));
    expect(await screen.findByText(/A senha ainda precisa de: um símbolo/)).toBeInTheDocument();
    expect(screen.getByText('As senhas não coincidem.')).toBeInTheDocument();
    expect(signUp).not.toHaveBeenCalled();
    await expectNoAxeViolations(container);
  });

  it('toggles password visibility', async () => {
    const user = userEvent.setup();
    renderPage();
    const input = screen.getByLabelText('Senha', { exact: true });
    expect(input).toHaveAttribute('type', 'password');
    await user.click(screen.getAllByRole('button', { name: 'Mostrar senha' })[0]!);
    expect(input).toHaveAttribute('type', 'text');
  });
});
