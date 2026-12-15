# SPEC-008 — Categorias

| Campo | Valor |
|---|---|
| ID | SPEC-008 |
| Status | Em revisão |
| Requisitos cobertos | FR-CAT-01 … FR-CAT-04 |
| Depende de | SPEC-011, SPEC-016 |

## 1. Objetivo

Classificar receitas e despesas com categorias personalizáveis, em hierarquia de até dois níveis, que servem de contas de resultado no razão.

## 2. Requisitos funcionais

| ID | Requisito |
|---|---|
| FR-CAT-01 | Criar categorias de receita ou despesa, raiz ou subcategoria. |
| FR-CAT-02 | Editar nome, cor, ícone e pai. |
| FR-CAT-03 | Arquivar e reativar categorias. |
| FR-CAT-04 | Workspace novo recebe um conjunto padrão de categorias editáveis. |

## 3. Modelo

`Category`: `id`, `workspaceId`, `ledgerAccountId` (1:1, natureza INCOME/EXPENSE), `kind` (`INCOME` \| `EXPENSE`), `name` (1–60), `parentId?`, `color?`, `icon?`, `status` (`ACTIVE` \| `ARCHIVED`), `isSystemDefault` (informativo), `version`.

## 4. Regras de negócio

- **BR-008-01** Hierarquia de no máximo **2 níveis**: o pai deve ser raiz (`CATEGORY_MAX_DEPTH`). Uma categoria com filhos não pode virar subcategoria.
- **BR-008-02** Filho tem o mesmo `kind` do pai (`CATEGORY_KIND_MISMATCH`).
- **BR-008-03** Nome único entre irmãos ativos (mesmo pai, ou raízes do mesmo `kind`), ignorando caixa e acentos (`CATEGORY_NAME_TAKEN`).
- **BR-008-04** `kind` imutável após a categoria ter qualquer partida ou movimentação (`CATEGORY_KIND_CHANGE_NOT_ALLOWED`).
- **BR-008-05** Movimentações podem usar categoria raiz ou subcategoria. A hierarquia é **apenas de apresentação**: mudar o pai não gera lançamentos; relatórios agregam subcategorias no pai pela hierarquia **atual**.
- **BR-008-06** Arquivamento exige ausência de movimentações `PLANNED` e de séries ativas que usem a categoria ou suas subcategorias (`CATEGORY_IN_USE`, com contagens). Arquivar uma raiz arquiva suas subcategorias na mesma transação.
- **BR-008-07** Reativar subcategoria exige pai ativo (`PARENT_ARCHIVED`). Reativar raiz não reativa filhos automaticamente.
- **BR-008-08** Categoria arquivada: não pode ser usada em novas movimentações, liquidações nem como destino de reclassificação; permanece em relatórios históricos e pode receber partidas de **estorno** apenas se reativada (INV-08; ver SPEC-010 BR-010-16).
- **BR-008-09** Limite: 500 categorias por workspace (`LIMIT_EXCEEDED`).
- **BR-008-10** Categorias não são excluídas fisicamente.
- **BR-008-11** Conjunto padrão (pt-BR), criado com o workspace:
  - Receita: Salário; Rendimentos; Vendas e serviços; Reembolsos; Outras receitas.
  - Despesa: Moradia (Aluguel, Condomínio, Energia, Água, Internet); Alimentação (Mercado, Restaurantes); Transporte (Combustível, Transporte público); Saúde; Educação; Lazer; Compras; Impostos e taxas; Tarifas bancárias; Outras despesas.

## 5. Contratos GraphQL (rascunho)

```graphql
enum CategoryKind { INCOME EXPENSE }
type Category implements Node {
  id: ID!  kind: CategoryKind!  name: String!  status: CategoryStatus!
  parent: Category  children(includeArchived: Boolean = false): [Category!]!
  fullName: String!    # "Moradia › Aluguel"
  color: String  icon: CategoryIcon  version: Int!
}
type Query { categories(kind: CategoryKind, includeArchived: Boolean = false): [Category!]! }  # lista completa (≤ 500), sem paginação
type Mutation {
  createCategory(input: CreateCategoryInput!): CreateCategoryPayload!
  updateCategory(input: UpdateCategoryInput!): UpdateCategoryPayload!
  archiveCategory(input: ArchiveCategoryInput!): ArchiveCategoryPayload!
  unarchiveCategory(input: UnarchiveCategoryInput!): UnarchiveCategoryPayload!
}
```

> `categories` não é paginada: o limite de 500 e o uso em seletores justificam lista completa (exceção documentada à regra de conexões).

## 6. Critérios de aceite

- **AC-008-01** Workspace novo possui as categorias padrão, ativas e editáveis.
- **AC-008-02** Criar subcategoria de subcategoria → `CATEGORY_MAX_DEPTH`.
- **AC-008-03** Subcategoria de despesa sob raiz de receita → `CATEGORY_KIND_MISMATCH`.
- **AC-008-04** Arquivar categoria usada por prevista → `CATEGORY_IN_USE`; após cancelar/liquidar a prevista → sucesso.
- **AC-008-05** Arquivar raiz arquiva os filhos; reativar filho com pai arquivado → `PARENT_ARCHIVED`.
- **AC-008-06** Mover "Restaurantes" de Alimentação para Lazer: nenhum lançamento novo; relatório por categoria raiz passa a somar Restaurantes em Lazer em todos os períodos.
- **AC-008-07** Usar categoria arquivada em nova despesa → `CATEGORY_ARCHIVED`.
- **AC-008-08** Mudar `kind` de categoria com movimentações → `CATEGORY_KIND_CHANGE_NOT_ALLOWED`.

## 7. Autorização

| Operação | Owner | Admin | Editor | Viewer |
|---|---|---|---|---|
| consultar | ✔ | ✔ | ✔ | ✔ |
| criar/editar/arquivar/reativar | ✔ | ✔ | ✔ | ✘ |

## 8. Testes

Unitário (hierarquia, nomes), integração (arquivamento sob concorrência com criação de prevista), GraphQL, componente de seletor hierárquico no frontend.
