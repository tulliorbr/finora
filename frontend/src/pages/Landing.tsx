import { Link } from 'react-router';
import {
  ArrowRight, BarChart3, BookLock, CalendarClock, FileUp, Fingerprint, Gauge, Layers, Repeat, ShieldCheck, Users,
} from 'lucide-react';
import { Logo } from '../components/Logo';

const FEATURES = [
  { icon: BookLock, title: 'Razão de partidas dobradas', text: 'Cada movimentação gera lançamentos balanceados num livro imutável. Correções viram estornos ou ajustes, nunca edição silenciosa.' },
  { icon: CalendarClock, title: 'Contas a pagar e a receber', text: 'Vencimento, pagamento e competência separados. Veja o que vence no mês e o saldo projetado antes de o dinheiro sair.' },
  { icon: Repeat, title: 'Recorrências', text: 'Aluguel, salário e assinaturas viram séries mensais, semanais ou anuais, com edição “só esta” ou “desta em diante”.' },
  { icon: FileUp, title: 'Importação de extratos', text: 'Envie o CSV do banco, mapeie as colunas uma vez e revise duplicadas antes de confirmar.' },
  { icon: BarChart3, title: 'Relatórios em caixa ou competência', text: 'Resultado mensal, despesas por categoria, fluxo de caixa e comparação entre períodos, com exportação CSV.' },
  { icon: Users, title: 'Workspaces compartilhados', text: 'Convide a família ou o sócio com papéis de proprietário, administrador, editor ou leitor.' },
];

const STEPS = [
  { n: '1', title: 'Crie suas contas', text: 'Conta corrente, poupança, cartão, carteira e investimentos, cada uma com saldo inicial.' },
  { n: '2', title: 'Registre ou importe', text: 'Lance despesas e receitas em segundos ou traga o extrato do banco em CSV.' },
  { n: '3', title: 'Acompanhe e planeje', text: 'Painel com saldo consolidado, previstos do mês e para onde o dinheiro está indo.' },
];

/** Public home (before sign-in): what Finora is, what it does and how it is built. */
export default function Landing() {
  return (
    <div className="landing">
      <a className="skip-link" href="#main">Pular para o conteúdo</a>
      <header className="landing__nav">
        <div className="landing__container landing__nav-inner">
          <Link to="/" className="landing__brand" aria-label="Finora — início"><Logo /></Link>
          <nav aria-label="Seções" className="landing__links">
            <a href="#recursos">Recursos</a>
            <a href="#como-funciona">Como funciona</a>
            <a href="#seguranca">Segurança</a>
          </nav>
          <div className="landing__actions">
            <Link to="/login" className="button button--ghost">Entrar</Link>
            <Link to="/register" className="button">Criar conta</Link>
          </div>
        </div>
      </header>

      <main id="main">
        <section className="hero">
          <div className="landing__container hero__inner">
            <div className="hero__copy">
              <span className="eyebrow"><ShieldCheck size={16} aria-hidden="true" /> Finanças pessoais e de pequenos negócios</span>
              <h1>Seu dinheiro organizado com a precisão de um livro contábil.</h1>
              <p className="hero__lead">
                O Finora junta contas, cartões, contas a pagar e relatórios num só lugar. Por baixo, um razão de partidas
                dobradas garante que cada centavo fecha.
              </p>
              <div className="hero__cta">
                <Link to="/register" className="button button--lg">Começar agora <ArrowRight size={18} aria-hidden="true" /></Link>
                <Link to="/login" className="button button--lg button--ghost">Já tenho conta</Link>
              </div>
              <ul className="hero__bullets">
                <li>Sem planilhas</li><li>Saldo sempre reconciliado</li><li>Exporta para CSV</li>
              </ul>
            </div>
            <HeroPreview />
          </div>
        </section>

        <section id="recursos" className="landing__section">
          <div className="landing__container">
            <h2 className="section-title">Tudo o que você precisa para fechar o mês</h2>
            <p className="section-lead">Recursos pensados para quem quer clareza, não só um extrato bonito.</p>
            <div className="features">
              {FEATURES.map(({ icon: Icon, title, text }) => (
                <article key={title} className="feature">
                  <span className="feature__icon"><Icon size={22} aria-hidden="true" /></span>
                  <h3>{title}</h3>
                  <p>{text}</p>
                </article>
              ))}
            </div>
          </div>
        </section>

        <section id="como-funciona" className="landing__section landing__section--alt">
          <div className="landing__container">
            <h2 className="section-title">Como funciona</h2>
            <ol className="steps">
              {STEPS.map((s) => (
                <li key={s.n} className="step">
                  <span className="step__n" aria-hidden="true">{s.n}</span>
                  <h3>{s.title}</h3>
                  <p>{s.text}</p>
                </li>
              ))}
            </ol>
          </div>
        </section>

        <section id="seguranca" className="landing__section">
          <div className="landing__container trust">
            <div>
              <h2 className="section-title">Seguro por construção</h2>
              <p className="section-lead">Regras financeiras e de segurança garantidas no banco de dados, não só na tela.</p>
            </div>
            <ul className="trust__list">
              <li><Fingerprint size={20} aria-hidden="true" /><span><strong>Sessão por cookie seguro</strong> com proteção CSRF, bloqueio por tentativas e senhas fortes.</span></li>
              <li><Layers size={20} aria-hidden="true" /><span><strong>Ledger append-only</strong>: lançamentos não podem ser alterados nem apagados.</span></li>
              <li><Gauge size={20} aria-hidden="true" /><span><strong>Idempotência</strong>: um clique duplo nunca cria duas movimentações.</span></li>
              <li><ShieldCheck size={20} aria-hidden="true" /><span><strong>Dados isolados por workspace</strong>, com papéis e auditoria de cada alteração.</span></li>
            </ul>
          </div>
        </section>

        <section className="landing__section cta-band">
          <div className="landing__container cta-band__inner">
            <h2>Pronto para enxergar seu mês inteiro?</h2>
            <Link to="/register" className="button button--lg button--light">Criar minha conta <ArrowRight size={18} aria-hidden="true" /></Link>
          </div>
        </section>
      </main>

      <footer className="landing__footer">
        <div className="landing__container landing__footer-inner">
          <Logo size={22} />
          <p>Projeto de portfólio. React, .NET, GraphQL e PostgreSQL. Todos os dados de exemplo são simulados.</p>
        </div>
      </footer>
    </div>
  );
}

/** Decorative product preview drawn in HTML/CSS (no screenshot), hidden from assistive tech. */
function HeroPreview() {
  const bars = [62, 48, 70, 55, 66, 52];
  const out = [44, 36, 40, 46, 41, 33];
  return (
    <div className="preview" aria-hidden="true">
      <div className="preview__window">
        <div className="preview__dots"><span /><span /><span /></div>
        <div className="preview__tiles">
          <div className="preview__tile"><small>Saldo consolidado</small><strong>R$ 84.526,94</strong></div>
          <div className="preview__tile"><small>Resultado do mês</small><strong className="preview__pos">+R$ 3.375,65</strong></div>
        </div>
        <div className="preview__chart">
          {bars.map((b, i) => (
            <div key={i} className="preview__group">
              <span className="preview__bar preview__bar--in" style={{ height: `${b}%` }} />
              <span className="preview__bar preview__bar--out" style={{ height: `${out[i]}%` }} />
            </div>
          ))}
        </div>
        <ul className="preview__list">
          <li><span>Aluguel</span><span className="preview__neg">−R$ 2.350,00</span></li>
          <li><span>Salário</span><span className="preview__pos">+R$ 8.650,00</span></li>
          <li><span>Supermercado</span><span className="preview__neg">−R$ 329,27</span></li>
        </ul>
      </div>
      <div className="preview__float">
        <small>A pagar até 31/12</small>
        <strong>R$ 1.583,00</strong>
        <span>8 previstas</span>
      </div>
    </div>
  );
}
