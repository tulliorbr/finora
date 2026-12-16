# ADR-0013 — Componentes de interface

- Status: Aceito
- Data: 2026-12-16

## Contexto
Na revisão visual pós-entrega, o responsável apontou que a interface parecia antiga: listas suspensas e campos de data nativos do navegador (aparência diferente em cada navegador, calendário em inglês conforme o sistema), cantos retos e nenhuma página de apresentação antes do login. O `<dialog>` nativo também ficava numa camada acima de qualquer popover, o que impedia listas e calendários dentro de modais.

## Decisão
- **Radix UI primitives** (`react-select`, `react-popover`, `react-dialog`, `react-dropdown-menu`) para comportamento acessível (teclado, foco, ARIA, camadas), com estilo próprio em `styles.css`. Sem framework de CSS.
- **react-day-picker** com locale pt-BR para o calendário; o campo continua digitável com máscara `dd/mm/aaaa` e aceita colar data ISO (`components/controls.tsx`).
- **lucide-react** para ícones (tree-shaking por ícone) e fonte **Inter** servida localmente (`@fontsource-variable/inter`, sem CDN, compatível com a CSP `default-src 'self'`).
- Checkbox e rádio continuam nativos (semântica e formulários), só com aparência personalizada.
- Página inicial pública (`pages/Landing.tsx`) para visitantes não autenticados; login e cadastro em layout dividido.

## Consequências
- O orçamento de bundle inicial (NFR-PERF-10, 250 KB gzip) segue respeitado; a página inicial e as telas internas continuam em chunks separados.
- Testes usam `chooseOption` (Vitest) e `choose` (Playwright) para escolher opções; o jsdom recebeu polyfills de Pointer Events, `scrollIntoView` e `ResizeObserver`.
- axe continua sem violações (WCAG 2.2 AA), inclusive a regra de nome acessível igual ao texto visível.
