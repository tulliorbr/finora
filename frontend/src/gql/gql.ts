/* eslint-disable */
import * as types from './graphql';
import type { TypedDocumentNode as DocumentNode } from '@graphql-typed-document-node/core';

/**
 * Map of all GraphQL operations in the project.
 *
 * This map has several performance disadvantages:
 * 1. It is not tree-shakeable, so it will include all operations in the project.
 * 2. It is not minifiable, so the string of a GraphQL query will be multiple times inside the bundle.
 * 3. It does not support dead code elimination, so it will add unused operations.
 *
 * Therefore it is highly recommended to use the babel or swc plugin for production.
 * Learn more about it here: https://the-guild.dev/graphql/codegen/plugins/presets/preset-client#reducing-bundle-size
 */
type Documents = {
    "\n  query Viewer {\n    viewer { id displayName email workspaces { workspaceId workspaceName currency timeZone role } }\n  }\n": typeof types.ViewerDocument,
    "\n  mutation CreateTransaction($input: CreateTransactionInput!) {\n    createTransaction(input: $input) {\n      transaction { id status amount version type }\n      errors { __typename ... on Error { code message } ... on ValidationError { field } }\n    }\n  }\n": typeof types.CreateTransactionDocument,
    "\n  mutation CreateTransfer($input: CreateTransferInput!) {\n    createTransfer(input: $input) {\n      transaction { id status amount version type }\n      errors { __typename ... on Error { code message } ... on ValidationError { field } }\n    }\n  }\n": typeof types.CreateTransferDocument,
    "\n  mutation CreateRecurringSeries($input: CreateRecurringSeriesInput!) {\n    createRecurringSeries(input: $input) {\n      recurringSeries { id }\n      errors { __typename ... on Error { code message } ... on ValidationError { field } }\n    }\n  }\n": typeof types.CreateRecurringSeriesDocument,
    "\n  mutation UndoReverse($input: ReverseTransactionInput!) {\n    reverseTransaction(input: $input) {\n      transaction { id status reversedAmount version }\n      errors { __typename ... on Error { code message } }\n    }\n  }\n": typeof types.UndoReverseDocument,
    "\n  mutation UndoCancel($input: CancelTransactionInput!) {\n    cancelTransaction(input: $input) {\n      transaction { id status version }\n      errors { __typename ... on Error { code message } }\n    }\n  }\n": typeof types.UndoCancelDocument,
    "\n  query AccountOptions {\n    accounts(first: 100, filter: { statuses: [ACTIVE] }) {\n      edges { node { id name type currency currentBalance version } }\n    }\n  }\n": typeof types.AccountOptionsDocument,
    "\n  query CategoryOptions {\n    categories { id name kind parentId status }\n  }\n": typeof types.CategoryOptionsDocument,
    "mutation AcceptInvitation($input: AcceptInvitationInput!) { acceptInvitation(input: $input) { acceptedInvitation { workspaceId } errors { __typename ... on Error { code message } } } }": typeof types.AcceptInvitationDocument,
    "\n  query AccountStatement($id: UUID!, $from: LocalDate!, $to: LocalDate!, $includePlanned: Boolean!, $after: String, $projectTo: LocalDate!) {\n    account(id: $id) {\n      id name type currency status currentBalance projectedBalance(date: $projectTo)\n      statement(from: $from, to: $to, includePlanned: $includePlanned, first: 100, after: $after) {\n        summary { openingBalance inflows outflows closingBalance }\n        edges { cursor node { postingId transactionId amount runningBalance entryType effectiveDate description counterpartName } }\n        pageInfo { hasNextPage endCursor }\n        planned { id description amount type dueDate status isOverdue account { id } }\n      }\n    }\n  }\n": typeof types.AccountStatementDocument,
    "\n  query Accounts($statuses: [ResourceStatus!]) {\n    accounts(first: 100, filter: { statuses: $statuses }) {\n      edges { node { id name type currency status currentBalance version openingDate } }\n    }\n  }\n": typeof types.AccountsDocument,
    "\n  mutation CreateAccount($input: CreateAccountInput!) {\n    createAccount(input: $input) {\n      financialAccount { id name }\n      errors { __typename ... on Error { code message } ... on ValidationError { field } }\n    }\n  }\n": typeof types.CreateAccountDocument,
    "\n  mutation ArchiveAccount($input: ArchiveAccountInput!) {\n    archiveAccount(input: $input) { financialAccount { id status version } errors { __typename ... on Error { code message } } }\n  }\n": typeof types.ArchiveAccountDocument,
    "\n  mutation UnarchiveAccount($input: UnarchiveAccountInput!) {\n    unarchiveAccount(input: $input) { financialAccount { id status version } errors { __typename ... on Error { code message } } }\n  }\n": typeof types.UnarchiveAccountDocument,
    "\n  query CategoriesPage($includeArchived: Boolean!) {\n    categories(includeArchived: $includeArchived) { id name kind parentId status isSystemDefault version }\n  }\n": typeof types.CategoriesPageDocument,
    "mutation CreateCategory($input: CreateCategoryInput!) { createCategory(input: $input) { category { id } errors { __typename ... on Error { code message } } } }": typeof types.CreateCategoryDocument,
    "mutation UpdateCategory($input: UpdateCategoryInput!) { updateCategory(input: $input) { category { id name version } errors { __typename ... on Error { code message } } } }": typeof types.UpdateCategoryDocument,
    "mutation ArchiveCategory($input: ArchiveCategoryInput!) { archiveCategory(input: $input) { category { id status version } errors { __typename ... on Error { code message } } } }": typeof types.ArchiveCategoryDocument,
    "mutation UnarchiveCategory($input: UnarchiveCategoryInput!) { unarchiveCategory(input: $input) { category { id status version } errors { __typename ... on Error { code message } } } }": typeof types.UnarchiveCategoryDocument,
    "\n  query Dashboard {\n    dashboardSummary {\n      today monthStart monthEnd currency projectedMonthEndBalance\n      balance { total assets liabilities accounts { accountId name type balance } }\n      month { income expenses result }\n      openUntilMonthEnd { payableTotal overduePayableTotal receivableTotal overdueReceivableTotal payableCount overduePayableCount receivableCount overdueReceivableCount }\n      topExpenseCategories { categoryId name amount percentage }\n      lastSixMonths { year month income expenses result partial }\n    }\n  }\n": typeof types.DashboardDocument,
    "\n  query ImportDetail($id: UUID!, $classes: [ImportRowClassification!], $after: String) {\n    import(id: $id) {\n      id status fileName rowCount importedCount error version expiresAt completedAt\n      account { id name currency }\n      detected { encoding separator hasHeader header columnCount sample }\n      mapping { dateColumn dateFormat amountColumn creditColumn debitColumn decimalSeparator thousandsSeparator descriptionColumns externalIdColumn invertSign skipRows hasHeader }\n      summary { total new duplicates possibleDuplicates invalid included includedInflows includedOutflows imported }\n      rows(classification: $classes, first: 100, after: $after) {\n        totalCount\n        pageInfo { hasNextPage endCursor }\n        nodes { id lineNumber date amount description classification include error categoryId matchedTransactionId }\n      }\n    }\n  }\n": typeof types.ImportDetailDocument,
    "mutation SetImportMapping($input: SetImportMappingInput!) { setImportMapping(input: $input) { importBatch { id status version } errors { __typename ... on Error { code message } } } }": typeof types.SetImportMappingDocument,
    "mutation UpdateImportRows($input: UpdateImportRowsInput!) { updateImportRows(input: $input) { importBatch { id version } errors { __typename ... on Error { code message } } } }": typeof types.UpdateImportRowsDocument,
    "mutation ConfirmImport($input: ConfirmImportInput!) { confirmImport(input: $input) { importBatch { id status version } errors { __typename ... on Error { code message } } } }": typeof types.ConfirmImportDocument,
    "mutation CancelImport($input: CancelImportInput!) { cancelImport(input: $input) { importBatch { id status version } errors { __typename ... on Error { code message } } } }": typeof types.CancelImportDocument,
    "\n  query ImportsList {\n    imports(first: 50) { edges { node { id status fileName rowCount importedCount createdAt account { id name } } } }\n  }\n": typeof types.ImportsListDocument,
    "\n  query RecurringSeriesList($includeEnded: Boolean!) {\n    recurringSeries(includeEnded: $includeEnded) {\n      id type description amount currency frequency interval startDate endType untilDate occurrenceCount status version\n      account { id name } category { id name }\n    }\n  }\n": typeof types.RecurringSeriesListDocument,
    "\n  mutation EndRecurringSeries($input: EndRecurringSeriesInput!) {\n    endRecurringSeries(input: $input) { recurringSeries { id status version } errors { __typename ... on Error { code message } } }\n  }\n": typeof types.EndRecurringSeriesDocument,
    "\n  query FinancialReport($filter: ReportFilterInput!, $level: CategoryLevel!) {\n    financialReport(filter: $filter, categoryLevel: $level) {\n      currency generatedAt\n      totals { income expenses result }\n      monthly { year month income expenses result partial }\n      byCategory { income { categoryId name amount percentage } expenses { categoryId name amount percentage } nonPositive { categoryId name amount } }\n    }\n  }\n": typeof types.FinancialReportDocument,
    "\n  query CashFlow($from: LocalDate!, $to: LocalDate!, $granularity: Granularity!, $accountIds: [UUID!]) {\n    cashFlow(from: $from, to: $to, granularity: $granularity, accountIds: $accountIds) {\n      currency\n      buckets { start end openingBalance inflows outflows closingBalance projectedInflows projectedOutflows projectedClosingBalance isProjected }\n    }\n  }\n": typeof types.CashFlowDocument,
    "\n  query PeriodComparison($aFrom: LocalDate!, $aTo: LocalDate!, $bFrom: LocalDate!, $bTo: LocalDate!, $regime: ReportRegime!, $accountIds: [UUID!]) {\n    periodComparison(aFrom: $aFrom, aTo: $aTo, bFrom: $bFrom, bTo: $bTo, regime: $regime, accountIds: $accountIds) {\n      income { a b delta deltaPercent }\n      expenses { a b delta deltaPercent }\n      result { a b delta deltaPercent }\n      byCategory { categoryId name kind values { a b delta deltaPercent } }\n    }\n  }\n": typeof types.PeriodComparisonDocument,
    "\n  query Settings {\n    workspace { id name currency timeZone role version }\n    members { membershipId userId displayName email role joinedAt }\n  }\n": typeof types.SettingsDocument,
    "mutation UpdateWorkspace($input: UpdateWorkspaceInput!) { updateWorkspace(input: $input) { workspaceView { id name timeZone } errors { __typename ... on Error { code message } } } }": typeof types.UpdateWorkspaceDocument,
    "mutation CreateInvitation($input: CreateInvitationInput!) { createInvitation(input: $input) { createdInvitationResult { invitationId token expiresAt } errors { __typename ... on Error { code message } } } }": typeof types.CreateInvitationDocument,
    "mutation ChangeMemberRole($input: ChangeMemberRoleInput!) { changeMemberRole(input: $input) { done { id } errors { __typename ... on Error { code message } } } }": typeof types.ChangeMemberRoleDocument,
    "mutation RemoveMember($input: RemoveMemberInput!) { removeMember(input: $input) { done { id } errors { __typename ... on Error { code message } } } }": typeof types.RemoveMemberDocument,
    "\n  query TransactionDetail($id: UUID!) {\n    transaction(id: $id) {\n      id type status description notes amount reversedAmount netAmount currency competenceDate dueDate settlementDate cancelReason\n      origin version isOverdue createdAt occurrenceIndex isSeriesException\n      account { id name } destinationAccount { id name } category { id name kind } series { id description frequency }\n      createdBy { displayName }\n      entries { id type effectiveDate competenceDate reason createdAt postings { target amount } }\n    }\n  }\n": typeof types.TransactionDetailDocument,
    "mutation SettleTransaction($input: SettleTransactionInput!) { settleTransaction(input: $input) { transaction { id status version } errors { __typename ... on Error { code message } ... on ConcurrencyConflictError { currentVersion } } } }": typeof types.SettleTransactionDocument,
    "mutation CancelTransaction($input: CancelTransactionInput!) { cancelTransaction(input: $input) { transaction { id status version } errors { __typename ... on Error { code message } ... on ConcurrencyConflictError { currentVersion } } } }": typeof types.CancelTransactionDocument,
    "mutation ReverseTransaction($input: ReverseTransactionInput!) { reverseTransaction(input: $input) { transaction { id status version } errors { __typename ... on Error { code message } ... on ConcurrencyConflictError { currentVersion } } } }": typeof types.ReverseTransactionDocument,
    "mutation AdjustTransaction($input: AdjustTransactionInput!) { adjustTransaction(input: $input) { transaction { id status version } errors { __typename ... on Error { code message } ... on ConcurrencyConflictError { currentVersion } } } }": typeof types.AdjustTransactionDocument,
    "mutation ReclassifyTransaction($input: ReclassifyTransactionInput!) { reclassifyTransaction(input: $input) { transaction { id version } errors { __typename ... on Error { code message } ... on ConcurrencyConflictError { currentVersion } } } }": typeof types.ReclassifyTransactionDocument,
    "mutation UpdateTransaction($input: UpdateTransactionInput!) { updateTransaction(input: $input) { transaction { id version } errors { __typename ... on Error { code message } ... on ConcurrencyConflictError { currentVersion } } } }": typeof types.UpdateTransactionDocument,
    "\n  query Transactions($filter: TransactionFilterInput, $after: String) {\n    transactions(filter: $filter, first: 50, after: $after, orderBy: { field: DATE, descending: true }) {\n      edges { node {\n        id type status description amount netAmount dueDate settlementDate competenceDate isOverdue origin currency\n        account { id name } destinationAccount { id name } category { id name }\n      } }\n      pageInfo { hasNextPage endCursor }\n    }\n  }\n": typeof types.TransactionsDocument,
};
const documents: Documents = {
    "\n  query Viewer {\n    viewer { id displayName email workspaces { workspaceId workspaceName currency timeZone role } }\n  }\n": types.ViewerDocument,
    "\n  mutation CreateTransaction($input: CreateTransactionInput!) {\n    createTransaction(input: $input) {\n      transaction { id status amount version type }\n      errors { __typename ... on Error { code message } ... on ValidationError { field } }\n    }\n  }\n": types.CreateTransactionDocument,
    "\n  mutation CreateTransfer($input: CreateTransferInput!) {\n    createTransfer(input: $input) {\n      transaction { id status amount version type }\n      errors { __typename ... on Error { code message } ... on ValidationError { field } }\n    }\n  }\n": types.CreateTransferDocument,
    "\n  mutation CreateRecurringSeries($input: CreateRecurringSeriesInput!) {\n    createRecurringSeries(input: $input) {\n      recurringSeries { id }\n      errors { __typename ... on Error { code message } ... on ValidationError { field } }\n    }\n  }\n": types.CreateRecurringSeriesDocument,
    "\n  mutation UndoReverse($input: ReverseTransactionInput!) {\n    reverseTransaction(input: $input) {\n      transaction { id status reversedAmount version }\n      errors { __typename ... on Error { code message } }\n    }\n  }\n": types.UndoReverseDocument,
    "\n  mutation UndoCancel($input: CancelTransactionInput!) {\n    cancelTransaction(input: $input) {\n      transaction { id status version }\n      errors { __typename ... on Error { code message } }\n    }\n  }\n": types.UndoCancelDocument,
    "\n  query AccountOptions {\n    accounts(first: 100, filter: { statuses: [ACTIVE] }) {\n      edges { node { id name type currency currentBalance version } }\n    }\n  }\n": types.AccountOptionsDocument,
    "\n  query CategoryOptions {\n    categories { id name kind parentId status }\n  }\n": types.CategoryOptionsDocument,
    "mutation AcceptInvitation($input: AcceptInvitationInput!) { acceptInvitation(input: $input) { acceptedInvitation { workspaceId } errors { __typename ... on Error { code message } } } }": types.AcceptInvitationDocument,
    "\n  query AccountStatement($id: UUID!, $from: LocalDate!, $to: LocalDate!, $includePlanned: Boolean!, $after: String, $projectTo: LocalDate!) {\n    account(id: $id) {\n      id name type currency status currentBalance projectedBalance(date: $projectTo)\n      statement(from: $from, to: $to, includePlanned: $includePlanned, first: 100, after: $after) {\n        summary { openingBalance inflows outflows closingBalance }\n        edges { cursor node { postingId transactionId amount runningBalance entryType effectiveDate description counterpartName } }\n        pageInfo { hasNextPage endCursor }\n        planned { id description amount type dueDate status isOverdue account { id } }\n      }\n    }\n  }\n": types.AccountStatementDocument,
    "\n  query Accounts($statuses: [ResourceStatus!]) {\n    accounts(first: 100, filter: { statuses: $statuses }) {\n      edges { node { id name type currency status currentBalance version openingDate } }\n    }\n  }\n": types.AccountsDocument,
    "\n  mutation CreateAccount($input: CreateAccountInput!) {\n    createAccount(input: $input) {\n      financialAccount { id name }\n      errors { __typename ... on Error { code message } ... on ValidationError { field } }\n    }\n  }\n": types.CreateAccountDocument,
    "\n  mutation ArchiveAccount($input: ArchiveAccountInput!) {\n    archiveAccount(input: $input) { financialAccount { id status version } errors { __typename ... on Error { code message } } }\n  }\n": types.ArchiveAccountDocument,
    "\n  mutation UnarchiveAccount($input: UnarchiveAccountInput!) {\n    unarchiveAccount(input: $input) { financialAccount { id status version } errors { __typename ... on Error { code message } } }\n  }\n": types.UnarchiveAccountDocument,
    "\n  query CategoriesPage($includeArchived: Boolean!) {\n    categories(includeArchived: $includeArchived) { id name kind parentId status isSystemDefault version }\n  }\n": types.CategoriesPageDocument,
    "mutation CreateCategory($input: CreateCategoryInput!) { createCategory(input: $input) { category { id } errors { __typename ... on Error { code message } } } }": types.CreateCategoryDocument,
    "mutation UpdateCategory($input: UpdateCategoryInput!) { updateCategory(input: $input) { category { id name version } errors { __typename ... on Error { code message } } } }": types.UpdateCategoryDocument,
    "mutation ArchiveCategory($input: ArchiveCategoryInput!) { archiveCategory(input: $input) { category { id status version } errors { __typename ... on Error { code message } } } }": types.ArchiveCategoryDocument,
    "mutation UnarchiveCategory($input: UnarchiveCategoryInput!) { unarchiveCategory(input: $input) { category { id status version } errors { __typename ... on Error { code message } } } }": types.UnarchiveCategoryDocument,
    "\n  query Dashboard {\n    dashboardSummary {\n      today monthStart monthEnd currency projectedMonthEndBalance\n      balance { total assets liabilities accounts { accountId name type balance } }\n      month { income expenses result }\n      openUntilMonthEnd { payableTotal overduePayableTotal receivableTotal overdueReceivableTotal payableCount overduePayableCount receivableCount overdueReceivableCount }\n      topExpenseCategories { categoryId name amount percentage }\n      lastSixMonths { year month income expenses result partial }\n    }\n  }\n": types.DashboardDocument,
    "\n  query ImportDetail($id: UUID!, $classes: [ImportRowClassification!], $after: String) {\n    import(id: $id) {\n      id status fileName rowCount importedCount error version expiresAt completedAt\n      account { id name currency }\n      detected { encoding separator hasHeader header columnCount sample }\n      mapping { dateColumn dateFormat amountColumn creditColumn debitColumn decimalSeparator thousandsSeparator descriptionColumns externalIdColumn invertSign skipRows hasHeader }\n      summary { total new duplicates possibleDuplicates invalid included includedInflows includedOutflows imported }\n      rows(classification: $classes, first: 100, after: $after) {\n        totalCount\n        pageInfo { hasNextPage endCursor }\n        nodes { id lineNumber date amount description classification include error categoryId matchedTransactionId }\n      }\n    }\n  }\n": types.ImportDetailDocument,
    "mutation SetImportMapping($input: SetImportMappingInput!) { setImportMapping(input: $input) { importBatch { id status version } errors { __typename ... on Error { code message } } } }": types.SetImportMappingDocument,
    "mutation UpdateImportRows($input: UpdateImportRowsInput!) { updateImportRows(input: $input) { importBatch { id version } errors { __typename ... on Error { code message } } } }": types.UpdateImportRowsDocument,
    "mutation ConfirmImport($input: ConfirmImportInput!) { confirmImport(input: $input) { importBatch { id status version } errors { __typename ... on Error { code message } } } }": types.ConfirmImportDocument,
    "mutation CancelImport($input: CancelImportInput!) { cancelImport(input: $input) { importBatch { id status version } errors { __typename ... on Error { code message } } } }": types.CancelImportDocument,
    "\n  query ImportsList {\n    imports(first: 50) { edges { node { id status fileName rowCount importedCount createdAt account { id name } } } }\n  }\n": types.ImportsListDocument,
    "\n  query RecurringSeriesList($includeEnded: Boolean!) {\n    recurringSeries(includeEnded: $includeEnded) {\n      id type description amount currency frequency interval startDate endType untilDate occurrenceCount status version\n      account { id name } category { id name }\n    }\n  }\n": types.RecurringSeriesListDocument,
    "\n  mutation EndRecurringSeries($input: EndRecurringSeriesInput!) {\n    endRecurringSeries(input: $input) { recurringSeries { id status version } errors { __typename ... on Error { code message } } }\n  }\n": types.EndRecurringSeriesDocument,
    "\n  query FinancialReport($filter: ReportFilterInput!, $level: CategoryLevel!) {\n    financialReport(filter: $filter, categoryLevel: $level) {\n      currency generatedAt\n      totals { income expenses result }\n      monthly { year month income expenses result partial }\n      byCategory { income { categoryId name amount percentage } expenses { categoryId name amount percentage } nonPositive { categoryId name amount } }\n    }\n  }\n": types.FinancialReportDocument,
    "\n  query CashFlow($from: LocalDate!, $to: LocalDate!, $granularity: Granularity!, $accountIds: [UUID!]) {\n    cashFlow(from: $from, to: $to, granularity: $granularity, accountIds: $accountIds) {\n      currency\n      buckets { start end openingBalance inflows outflows closingBalance projectedInflows projectedOutflows projectedClosingBalance isProjected }\n    }\n  }\n": types.CashFlowDocument,
    "\n  query PeriodComparison($aFrom: LocalDate!, $aTo: LocalDate!, $bFrom: LocalDate!, $bTo: LocalDate!, $regime: ReportRegime!, $accountIds: [UUID!]) {\n    periodComparison(aFrom: $aFrom, aTo: $aTo, bFrom: $bFrom, bTo: $bTo, regime: $regime, accountIds: $accountIds) {\n      income { a b delta deltaPercent }\n      expenses { a b delta deltaPercent }\n      result { a b delta deltaPercent }\n      byCategory { categoryId name kind values { a b delta deltaPercent } }\n    }\n  }\n": types.PeriodComparisonDocument,
    "\n  query Settings {\n    workspace { id name currency timeZone role version }\n    members { membershipId userId displayName email role joinedAt }\n  }\n": types.SettingsDocument,
    "mutation UpdateWorkspace($input: UpdateWorkspaceInput!) { updateWorkspace(input: $input) { workspaceView { id name timeZone } errors { __typename ... on Error { code message } } } }": types.UpdateWorkspaceDocument,
    "mutation CreateInvitation($input: CreateInvitationInput!) { createInvitation(input: $input) { createdInvitationResult { invitationId token expiresAt } errors { __typename ... on Error { code message } } } }": types.CreateInvitationDocument,
    "mutation ChangeMemberRole($input: ChangeMemberRoleInput!) { changeMemberRole(input: $input) { done { id } errors { __typename ... on Error { code message } } } }": types.ChangeMemberRoleDocument,
    "mutation RemoveMember($input: RemoveMemberInput!) { removeMember(input: $input) { done { id } errors { __typename ... on Error { code message } } } }": types.RemoveMemberDocument,
    "\n  query TransactionDetail($id: UUID!) {\n    transaction(id: $id) {\n      id type status description notes amount reversedAmount netAmount currency competenceDate dueDate settlementDate cancelReason\n      origin version isOverdue createdAt occurrenceIndex isSeriesException\n      account { id name } destinationAccount { id name } category { id name kind } series { id description frequency }\n      createdBy { displayName }\n      entries { id type effectiveDate competenceDate reason createdAt postings { target amount } }\n    }\n  }\n": types.TransactionDetailDocument,
    "mutation SettleTransaction($input: SettleTransactionInput!) { settleTransaction(input: $input) { transaction { id status version } errors { __typename ... on Error { code message } ... on ConcurrencyConflictError { currentVersion } } } }": types.SettleTransactionDocument,
    "mutation CancelTransaction($input: CancelTransactionInput!) { cancelTransaction(input: $input) { transaction { id status version } errors { __typename ... on Error { code message } ... on ConcurrencyConflictError { currentVersion } } } }": types.CancelTransactionDocument,
    "mutation ReverseTransaction($input: ReverseTransactionInput!) { reverseTransaction(input: $input) { transaction { id status version } errors { __typename ... on Error { code message } ... on ConcurrencyConflictError { currentVersion } } } }": types.ReverseTransactionDocument,
    "mutation AdjustTransaction($input: AdjustTransactionInput!) { adjustTransaction(input: $input) { transaction { id status version } errors { __typename ... on Error { code message } ... on ConcurrencyConflictError { currentVersion } } } }": types.AdjustTransactionDocument,
    "mutation ReclassifyTransaction($input: ReclassifyTransactionInput!) { reclassifyTransaction(input: $input) { transaction { id version } errors { __typename ... on Error { code message } ... on ConcurrencyConflictError { currentVersion } } } }": types.ReclassifyTransactionDocument,
    "mutation UpdateTransaction($input: UpdateTransactionInput!) { updateTransaction(input: $input) { transaction { id version } errors { __typename ... on Error { code message } ... on ConcurrencyConflictError { currentVersion } } } }": types.UpdateTransactionDocument,
    "\n  query Transactions($filter: TransactionFilterInput, $after: String) {\n    transactions(filter: $filter, first: 50, after: $after, orderBy: { field: DATE, descending: true }) {\n      edges { node {\n        id type status description amount netAmount dueDate settlementDate competenceDate isOverdue origin currency\n        account { id name } destinationAccount { id name } category { id name }\n      } }\n      pageInfo { hasNextPage endCursor }\n    }\n  }\n": types.TransactionsDocument,
};

/**
 * The graphql function is used to parse GraphQL queries into a document that can be used by GraphQL clients.
 *
 *
 * @example
 * ```ts
 * const query = graphql(`query GetUser($id: ID!) { user(id: $id) { name } }`);
 * ```
 *
 * The query argument is unknown!
 * Please regenerate the types.
 */
export function graphql(source: string): unknown;

/**
 * The graphql function is used to parse GraphQL queries into a document that can be used by GraphQL clients.
 */
export function graphql(source: "\n  query Viewer {\n    viewer { id displayName email workspaces { workspaceId workspaceName currency timeZone role } }\n  }\n"): (typeof documents)["\n  query Viewer {\n    viewer { id displayName email workspaces { workspaceId workspaceName currency timeZone role } }\n  }\n"];
/**
 * The graphql function is used to parse GraphQL queries into a document that can be used by GraphQL clients.
 */
export function graphql(source: "\n  mutation CreateTransaction($input: CreateTransactionInput!) {\n    createTransaction(input: $input) {\n      transaction { id status amount version type }\n      errors { __typename ... on Error { code message } ... on ValidationError { field } }\n    }\n  }\n"): (typeof documents)["\n  mutation CreateTransaction($input: CreateTransactionInput!) {\n    createTransaction(input: $input) {\n      transaction { id status amount version type }\n      errors { __typename ... on Error { code message } ... on ValidationError { field } }\n    }\n  }\n"];
/**
 * The graphql function is used to parse GraphQL queries into a document that can be used by GraphQL clients.
 */
export function graphql(source: "\n  mutation CreateTransfer($input: CreateTransferInput!) {\n    createTransfer(input: $input) {\n      transaction { id status amount version type }\n      errors { __typename ... on Error { code message } ... on ValidationError { field } }\n    }\n  }\n"): (typeof documents)["\n  mutation CreateTransfer($input: CreateTransferInput!) {\n    createTransfer(input: $input) {\n      transaction { id status amount version type }\n      errors { __typename ... on Error { code message } ... on ValidationError { field } }\n    }\n  }\n"];
/**
 * The graphql function is used to parse GraphQL queries into a document that can be used by GraphQL clients.
 */
export function graphql(source: "\n  mutation CreateRecurringSeries($input: CreateRecurringSeriesInput!) {\n    createRecurringSeries(input: $input) {\n      recurringSeries { id }\n      errors { __typename ... on Error { code message } ... on ValidationError { field } }\n    }\n  }\n"): (typeof documents)["\n  mutation CreateRecurringSeries($input: CreateRecurringSeriesInput!) {\n    createRecurringSeries(input: $input) {\n      recurringSeries { id }\n      errors { __typename ... on Error { code message } ... on ValidationError { field } }\n    }\n  }\n"];
/**
 * The graphql function is used to parse GraphQL queries into a document that can be used by GraphQL clients.
 */
export function graphql(source: "\n  mutation UndoReverse($input: ReverseTransactionInput!) {\n    reverseTransaction(input: $input) {\n      transaction { id status reversedAmount version }\n      errors { __typename ... on Error { code message } }\n    }\n  }\n"): (typeof documents)["\n  mutation UndoReverse($input: ReverseTransactionInput!) {\n    reverseTransaction(input: $input) {\n      transaction { id status reversedAmount version }\n      errors { __typename ... on Error { code message } }\n    }\n  }\n"];
/**
 * The graphql function is used to parse GraphQL queries into a document that can be used by GraphQL clients.
 */
export function graphql(source: "\n  mutation UndoCancel($input: CancelTransactionInput!) {\n    cancelTransaction(input: $input) {\n      transaction { id status version }\n      errors { __typename ... on Error { code message } }\n    }\n  }\n"): (typeof documents)["\n  mutation UndoCancel($input: CancelTransactionInput!) {\n    cancelTransaction(input: $input) {\n      transaction { id status version }\n      errors { __typename ... on Error { code message } }\n    }\n  }\n"];
/**
 * The graphql function is used to parse GraphQL queries into a document that can be used by GraphQL clients.
 */
export function graphql(source: "\n  query AccountOptions {\n    accounts(first: 100, filter: { statuses: [ACTIVE] }) {\n      edges { node { id name type currency currentBalance version } }\n    }\n  }\n"): (typeof documents)["\n  query AccountOptions {\n    accounts(first: 100, filter: { statuses: [ACTIVE] }) {\n      edges { node { id name type currency currentBalance version } }\n    }\n  }\n"];
/**
 * The graphql function is used to parse GraphQL queries into a document that can be used by GraphQL clients.
 */
export function graphql(source: "\n  query CategoryOptions {\n    categories { id name kind parentId status }\n  }\n"): (typeof documents)["\n  query CategoryOptions {\n    categories { id name kind parentId status }\n  }\n"];
/**
 * The graphql function is used to parse GraphQL queries into a document that can be used by GraphQL clients.
 */
export function graphql(source: "mutation AcceptInvitation($input: AcceptInvitationInput!) { acceptInvitation(input: $input) { acceptedInvitation { workspaceId } errors { __typename ... on Error { code message } } } }"): (typeof documents)["mutation AcceptInvitation($input: AcceptInvitationInput!) { acceptInvitation(input: $input) { acceptedInvitation { workspaceId } errors { __typename ... on Error { code message } } } }"];
/**
 * The graphql function is used to parse GraphQL queries into a document that can be used by GraphQL clients.
 */
export function graphql(source: "\n  query AccountStatement($id: UUID!, $from: LocalDate!, $to: LocalDate!, $includePlanned: Boolean!, $after: String, $projectTo: LocalDate!) {\n    account(id: $id) {\n      id name type currency status currentBalance projectedBalance(date: $projectTo)\n      statement(from: $from, to: $to, includePlanned: $includePlanned, first: 100, after: $after) {\n        summary { openingBalance inflows outflows closingBalance }\n        edges { cursor node { postingId transactionId amount runningBalance entryType effectiveDate description counterpartName } }\n        pageInfo { hasNextPage endCursor }\n        planned { id description amount type dueDate status isOverdue account { id } }\n      }\n    }\n  }\n"): (typeof documents)["\n  query AccountStatement($id: UUID!, $from: LocalDate!, $to: LocalDate!, $includePlanned: Boolean!, $after: String, $projectTo: LocalDate!) {\n    account(id: $id) {\n      id name type currency status currentBalance projectedBalance(date: $projectTo)\n      statement(from: $from, to: $to, includePlanned: $includePlanned, first: 100, after: $after) {\n        summary { openingBalance inflows outflows closingBalance }\n        edges { cursor node { postingId transactionId amount runningBalance entryType effectiveDate description counterpartName } }\n        pageInfo { hasNextPage endCursor }\n        planned { id description amount type dueDate status isOverdue account { id } }\n      }\n    }\n  }\n"];
/**
 * The graphql function is used to parse GraphQL queries into a document that can be used by GraphQL clients.
 */
export function graphql(source: "\n  query Accounts($statuses: [ResourceStatus!]) {\n    accounts(first: 100, filter: { statuses: $statuses }) {\n      edges { node { id name type currency status currentBalance version openingDate } }\n    }\n  }\n"): (typeof documents)["\n  query Accounts($statuses: [ResourceStatus!]) {\n    accounts(first: 100, filter: { statuses: $statuses }) {\n      edges { node { id name type currency status currentBalance version openingDate } }\n    }\n  }\n"];
/**
 * The graphql function is used to parse GraphQL queries into a document that can be used by GraphQL clients.
 */
export function graphql(source: "\n  mutation CreateAccount($input: CreateAccountInput!) {\n    createAccount(input: $input) {\n      financialAccount { id name }\n      errors { __typename ... on Error { code message } ... on ValidationError { field } }\n    }\n  }\n"): (typeof documents)["\n  mutation CreateAccount($input: CreateAccountInput!) {\n    createAccount(input: $input) {\n      financialAccount { id name }\n      errors { __typename ... on Error { code message } ... on ValidationError { field } }\n    }\n  }\n"];
/**
 * The graphql function is used to parse GraphQL queries into a document that can be used by GraphQL clients.
 */
export function graphql(source: "\n  mutation ArchiveAccount($input: ArchiveAccountInput!) {\n    archiveAccount(input: $input) { financialAccount { id status version } errors { __typename ... on Error { code message } } }\n  }\n"): (typeof documents)["\n  mutation ArchiveAccount($input: ArchiveAccountInput!) {\n    archiveAccount(input: $input) { financialAccount { id status version } errors { __typename ... on Error { code message } } }\n  }\n"];
/**
 * The graphql function is used to parse GraphQL queries into a document that can be used by GraphQL clients.
 */
export function graphql(source: "\n  mutation UnarchiveAccount($input: UnarchiveAccountInput!) {\n    unarchiveAccount(input: $input) { financialAccount { id status version } errors { __typename ... on Error { code message } } }\n  }\n"): (typeof documents)["\n  mutation UnarchiveAccount($input: UnarchiveAccountInput!) {\n    unarchiveAccount(input: $input) { financialAccount { id status version } errors { __typename ... on Error { code message } } }\n  }\n"];
/**
 * The graphql function is used to parse GraphQL queries into a document that can be used by GraphQL clients.
 */
export function graphql(source: "\n  query CategoriesPage($includeArchived: Boolean!) {\n    categories(includeArchived: $includeArchived) { id name kind parentId status isSystemDefault version }\n  }\n"): (typeof documents)["\n  query CategoriesPage($includeArchived: Boolean!) {\n    categories(includeArchived: $includeArchived) { id name kind parentId status isSystemDefault version }\n  }\n"];
/**
 * The graphql function is used to parse GraphQL queries into a document that can be used by GraphQL clients.
 */
export function graphql(source: "mutation CreateCategory($input: CreateCategoryInput!) { createCategory(input: $input) { category { id } errors { __typename ... on Error { code message } } } }"): (typeof documents)["mutation CreateCategory($input: CreateCategoryInput!) { createCategory(input: $input) { category { id } errors { __typename ... on Error { code message } } } }"];
/**
 * The graphql function is used to parse GraphQL queries into a document that can be used by GraphQL clients.
 */
export function graphql(source: "mutation UpdateCategory($input: UpdateCategoryInput!) { updateCategory(input: $input) { category { id name version } errors { __typename ... on Error { code message } } } }"): (typeof documents)["mutation UpdateCategory($input: UpdateCategoryInput!) { updateCategory(input: $input) { category { id name version } errors { __typename ... on Error { code message } } } }"];
/**
 * The graphql function is used to parse GraphQL queries into a document that can be used by GraphQL clients.
 */
export function graphql(source: "mutation ArchiveCategory($input: ArchiveCategoryInput!) { archiveCategory(input: $input) { category { id status version } errors { __typename ... on Error { code message } } } }"): (typeof documents)["mutation ArchiveCategory($input: ArchiveCategoryInput!) { archiveCategory(input: $input) { category { id status version } errors { __typename ... on Error { code message } } } }"];
/**
 * The graphql function is used to parse GraphQL queries into a document that can be used by GraphQL clients.
 */
export function graphql(source: "mutation UnarchiveCategory($input: UnarchiveCategoryInput!) { unarchiveCategory(input: $input) { category { id status version } errors { __typename ... on Error { code message } } } }"): (typeof documents)["mutation UnarchiveCategory($input: UnarchiveCategoryInput!) { unarchiveCategory(input: $input) { category { id status version } errors { __typename ... on Error { code message } } } }"];
/**
 * The graphql function is used to parse GraphQL queries into a document that can be used by GraphQL clients.
 */
export function graphql(source: "\n  query Dashboard {\n    dashboardSummary {\n      today monthStart monthEnd currency projectedMonthEndBalance\n      balance { total assets liabilities accounts { accountId name type balance } }\n      month { income expenses result }\n      openUntilMonthEnd { payableTotal overduePayableTotal receivableTotal overdueReceivableTotal payableCount overduePayableCount receivableCount overdueReceivableCount }\n      topExpenseCategories { categoryId name amount percentage }\n      lastSixMonths { year month income expenses result partial }\n    }\n  }\n"): (typeof documents)["\n  query Dashboard {\n    dashboardSummary {\n      today monthStart monthEnd currency projectedMonthEndBalance\n      balance { total assets liabilities accounts { accountId name type balance } }\n      month { income expenses result }\n      openUntilMonthEnd { payableTotal overduePayableTotal receivableTotal overdueReceivableTotal payableCount overduePayableCount receivableCount overdueReceivableCount }\n      topExpenseCategories { categoryId name amount percentage }\n      lastSixMonths { year month income expenses result partial }\n    }\n  }\n"];
/**
 * The graphql function is used to parse GraphQL queries into a document that can be used by GraphQL clients.
 */
export function graphql(source: "\n  query ImportDetail($id: UUID!, $classes: [ImportRowClassification!], $after: String) {\n    import(id: $id) {\n      id status fileName rowCount importedCount error version expiresAt completedAt\n      account { id name currency }\n      detected { encoding separator hasHeader header columnCount sample }\n      mapping { dateColumn dateFormat amountColumn creditColumn debitColumn decimalSeparator thousandsSeparator descriptionColumns externalIdColumn invertSign skipRows hasHeader }\n      summary { total new duplicates possibleDuplicates invalid included includedInflows includedOutflows imported }\n      rows(classification: $classes, first: 100, after: $after) {\n        totalCount\n        pageInfo { hasNextPage endCursor }\n        nodes { id lineNumber date amount description classification include error categoryId matchedTransactionId }\n      }\n    }\n  }\n"): (typeof documents)["\n  query ImportDetail($id: UUID!, $classes: [ImportRowClassification!], $after: String) {\n    import(id: $id) {\n      id status fileName rowCount importedCount error version expiresAt completedAt\n      account { id name currency }\n      detected { encoding separator hasHeader header columnCount sample }\n      mapping { dateColumn dateFormat amountColumn creditColumn debitColumn decimalSeparator thousandsSeparator descriptionColumns externalIdColumn invertSign skipRows hasHeader }\n      summary { total new duplicates possibleDuplicates invalid included includedInflows includedOutflows imported }\n      rows(classification: $classes, first: 100, after: $after) {\n        totalCount\n        pageInfo { hasNextPage endCursor }\n        nodes { id lineNumber date amount description classification include error categoryId matchedTransactionId }\n      }\n    }\n  }\n"];
/**
 * The graphql function is used to parse GraphQL queries into a document that can be used by GraphQL clients.
 */
export function graphql(source: "mutation SetImportMapping($input: SetImportMappingInput!) { setImportMapping(input: $input) { importBatch { id status version } errors { __typename ... on Error { code message } } } }"): (typeof documents)["mutation SetImportMapping($input: SetImportMappingInput!) { setImportMapping(input: $input) { importBatch { id status version } errors { __typename ... on Error { code message } } } }"];
/**
 * The graphql function is used to parse GraphQL queries into a document that can be used by GraphQL clients.
 */
export function graphql(source: "mutation UpdateImportRows($input: UpdateImportRowsInput!) { updateImportRows(input: $input) { importBatch { id version } errors { __typename ... on Error { code message } } } }"): (typeof documents)["mutation UpdateImportRows($input: UpdateImportRowsInput!) { updateImportRows(input: $input) { importBatch { id version } errors { __typename ... on Error { code message } } } }"];
/**
 * The graphql function is used to parse GraphQL queries into a document that can be used by GraphQL clients.
 */
export function graphql(source: "mutation ConfirmImport($input: ConfirmImportInput!) { confirmImport(input: $input) { importBatch { id status version } errors { __typename ... on Error { code message } } } }"): (typeof documents)["mutation ConfirmImport($input: ConfirmImportInput!) { confirmImport(input: $input) { importBatch { id status version } errors { __typename ... on Error { code message } } } }"];
/**
 * The graphql function is used to parse GraphQL queries into a document that can be used by GraphQL clients.
 */
export function graphql(source: "mutation CancelImport($input: CancelImportInput!) { cancelImport(input: $input) { importBatch { id status version } errors { __typename ... on Error { code message } } } }"): (typeof documents)["mutation CancelImport($input: CancelImportInput!) { cancelImport(input: $input) { importBatch { id status version } errors { __typename ... on Error { code message } } } }"];
/**
 * The graphql function is used to parse GraphQL queries into a document that can be used by GraphQL clients.
 */
export function graphql(source: "\n  query ImportsList {\n    imports(first: 50) { edges { node { id status fileName rowCount importedCount createdAt account { id name } } } }\n  }\n"): (typeof documents)["\n  query ImportsList {\n    imports(first: 50) { edges { node { id status fileName rowCount importedCount createdAt account { id name } } } }\n  }\n"];
/**
 * The graphql function is used to parse GraphQL queries into a document that can be used by GraphQL clients.
 */
export function graphql(source: "\n  query RecurringSeriesList($includeEnded: Boolean!) {\n    recurringSeries(includeEnded: $includeEnded) {\n      id type description amount currency frequency interval startDate endType untilDate occurrenceCount status version\n      account { id name } category { id name }\n    }\n  }\n"): (typeof documents)["\n  query RecurringSeriesList($includeEnded: Boolean!) {\n    recurringSeries(includeEnded: $includeEnded) {\n      id type description amount currency frequency interval startDate endType untilDate occurrenceCount status version\n      account { id name } category { id name }\n    }\n  }\n"];
/**
 * The graphql function is used to parse GraphQL queries into a document that can be used by GraphQL clients.
 */
export function graphql(source: "\n  mutation EndRecurringSeries($input: EndRecurringSeriesInput!) {\n    endRecurringSeries(input: $input) { recurringSeries { id status version } errors { __typename ... on Error { code message } } }\n  }\n"): (typeof documents)["\n  mutation EndRecurringSeries($input: EndRecurringSeriesInput!) {\n    endRecurringSeries(input: $input) { recurringSeries { id status version } errors { __typename ... on Error { code message } } }\n  }\n"];
/**
 * The graphql function is used to parse GraphQL queries into a document that can be used by GraphQL clients.
 */
export function graphql(source: "\n  query FinancialReport($filter: ReportFilterInput!, $level: CategoryLevel!) {\n    financialReport(filter: $filter, categoryLevel: $level) {\n      currency generatedAt\n      totals { income expenses result }\n      monthly { year month income expenses result partial }\n      byCategory { income { categoryId name amount percentage } expenses { categoryId name amount percentage } nonPositive { categoryId name amount } }\n    }\n  }\n"): (typeof documents)["\n  query FinancialReport($filter: ReportFilterInput!, $level: CategoryLevel!) {\n    financialReport(filter: $filter, categoryLevel: $level) {\n      currency generatedAt\n      totals { income expenses result }\n      monthly { year month income expenses result partial }\n      byCategory { income { categoryId name amount percentage } expenses { categoryId name amount percentage } nonPositive { categoryId name amount } }\n    }\n  }\n"];
/**
 * The graphql function is used to parse GraphQL queries into a document that can be used by GraphQL clients.
 */
export function graphql(source: "\n  query CashFlow($from: LocalDate!, $to: LocalDate!, $granularity: Granularity!, $accountIds: [UUID!]) {\n    cashFlow(from: $from, to: $to, granularity: $granularity, accountIds: $accountIds) {\n      currency\n      buckets { start end openingBalance inflows outflows closingBalance projectedInflows projectedOutflows projectedClosingBalance isProjected }\n    }\n  }\n"): (typeof documents)["\n  query CashFlow($from: LocalDate!, $to: LocalDate!, $granularity: Granularity!, $accountIds: [UUID!]) {\n    cashFlow(from: $from, to: $to, granularity: $granularity, accountIds: $accountIds) {\n      currency\n      buckets { start end openingBalance inflows outflows closingBalance projectedInflows projectedOutflows projectedClosingBalance isProjected }\n    }\n  }\n"];
/**
 * The graphql function is used to parse GraphQL queries into a document that can be used by GraphQL clients.
 */
export function graphql(source: "\n  query PeriodComparison($aFrom: LocalDate!, $aTo: LocalDate!, $bFrom: LocalDate!, $bTo: LocalDate!, $regime: ReportRegime!, $accountIds: [UUID!]) {\n    periodComparison(aFrom: $aFrom, aTo: $aTo, bFrom: $bFrom, bTo: $bTo, regime: $regime, accountIds: $accountIds) {\n      income { a b delta deltaPercent }\n      expenses { a b delta deltaPercent }\n      result { a b delta deltaPercent }\n      byCategory { categoryId name kind values { a b delta deltaPercent } }\n    }\n  }\n"): (typeof documents)["\n  query PeriodComparison($aFrom: LocalDate!, $aTo: LocalDate!, $bFrom: LocalDate!, $bTo: LocalDate!, $regime: ReportRegime!, $accountIds: [UUID!]) {\n    periodComparison(aFrom: $aFrom, aTo: $aTo, bFrom: $bFrom, bTo: $bTo, regime: $regime, accountIds: $accountIds) {\n      income { a b delta deltaPercent }\n      expenses { a b delta deltaPercent }\n      result { a b delta deltaPercent }\n      byCategory { categoryId name kind values { a b delta deltaPercent } }\n    }\n  }\n"];
/**
 * The graphql function is used to parse GraphQL queries into a document that can be used by GraphQL clients.
 */
export function graphql(source: "\n  query Settings {\n    workspace { id name currency timeZone role version }\n    members { membershipId userId displayName email role joinedAt }\n  }\n"): (typeof documents)["\n  query Settings {\n    workspace { id name currency timeZone role version }\n    members { membershipId userId displayName email role joinedAt }\n  }\n"];
/**
 * The graphql function is used to parse GraphQL queries into a document that can be used by GraphQL clients.
 */
export function graphql(source: "mutation UpdateWorkspace($input: UpdateWorkspaceInput!) { updateWorkspace(input: $input) { workspaceView { id name timeZone } errors { __typename ... on Error { code message } } } }"): (typeof documents)["mutation UpdateWorkspace($input: UpdateWorkspaceInput!) { updateWorkspace(input: $input) { workspaceView { id name timeZone } errors { __typename ... on Error { code message } } } }"];
/**
 * The graphql function is used to parse GraphQL queries into a document that can be used by GraphQL clients.
 */
export function graphql(source: "mutation CreateInvitation($input: CreateInvitationInput!) { createInvitation(input: $input) { createdInvitationResult { invitationId token expiresAt } errors { __typename ... on Error { code message } } } }"): (typeof documents)["mutation CreateInvitation($input: CreateInvitationInput!) { createInvitation(input: $input) { createdInvitationResult { invitationId token expiresAt } errors { __typename ... on Error { code message } } } }"];
/**
 * The graphql function is used to parse GraphQL queries into a document that can be used by GraphQL clients.
 */
export function graphql(source: "mutation ChangeMemberRole($input: ChangeMemberRoleInput!) { changeMemberRole(input: $input) { done { id } errors { __typename ... on Error { code message } } } }"): (typeof documents)["mutation ChangeMemberRole($input: ChangeMemberRoleInput!) { changeMemberRole(input: $input) { done { id } errors { __typename ... on Error { code message } } } }"];
/**
 * The graphql function is used to parse GraphQL queries into a document that can be used by GraphQL clients.
 */
export function graphql(source: "mutation RemoveMember($input: RemoveMemberInput!) { removeMember(input: $input) { done { id } errors { __typename ... on Error { code message } } } }"): (typeof documents)["mutation RemoveMember($input: RemoveMemberInput!) { removeMember(input: $input) { done { id } errors { __typename ... on Error { code message } } } }"];
/**
 * The graphql function is used to parse GraphQL queries into a document that can be used by GraphQL clients.
 */
export function graphql(source: "\n  query TransactionDetail($id: UUID!) {\n    transaction(id: $id) {\n      id type status description notes amount reversedAmount netAmount currency competenceDate dueDate settlementDate cancelReason\n      origin version isOverdue createdAt occurrenceIndex isSeriesException\n      account { id name } destinationAccount { id name } category { id name kind } series { id description frequency }\n      createdBy { displayName }\n      entries { id type effectiveDate competenceDate reason createdAt postings { target amount } }\n    }\n  }\n"): (typeof documents)["\n  query TransactionDetail($id: UUID!) {\n    transaction(id: $id) {\n      id type status description notes amount reversedAmount netAmount currency competenceDate dueDate settlementDate cancelReason\n      origin version isOverdue createdAt occurrenceIndex isSeriesException\n      account { id name } destinationAccount { id name } category { id name kind } series { id description frequency }\n      createdBy { displayName }\n      entries { id type effectiveDate competenceDate reason createdAt postings { target amount } }\n    }\n  }\n"];
/**
 * The graphql function is used to parse GraphQL queries into a document that can be used by GraphQL clients.
 */
export function graphql(source: "mutation SettleTransaction($input: SettleTransactionInput!) { settleTransaction(input: $input) { transaction { id status version } errors { __typename ... on Error { code message } ... on ConcurrencyConflictError { currentVersion } } } }"): (typeof documents)["mutation SettleTransaction($input: SettleTransactionInput!) { settleTransaction(input: $input) { transaction { id status version } errors { __typename ... on Error { code message } ... on ConcurrencyConflictError { currentVersion } } } }"];
/**
 * The graphql function is used to parse GraphQL queries into a document that can be used by GraphQL clients.
 */
export function graphql(source: "mutation CancelTransaction($input: CancelTransactionInput!) { cancelTransaction(input: $input) { transaction { id status version } errors { __typename ... on Error { code message } ... on ConcurrencyConflictError { currentVersion } } } }"): (typeof documents)["mutation CancelTransaction($input: CancelTransactionInput!) { cancelTransaction(input: $input) { transaction { id status version } errors { __typename ... on Error { code message } ... on ConcurrencyConflictError { currentVersion } } } }"];
/**
 * The graphql function is used to parse GraphQL queries into a document that can be used by GraphQL clients.
 */
export function graphql(source: "mutation ReverseTransaction($input: ReverseTransactionInput!) { reverseTransaction(input: $input) { transaction { id status version } errors { __typename ... on Error { code message } ... on ConcurrencyConflictError { currentVersion } } } }"): (typeof documents)["mutation ReverseTransaction($input: ReverseTransactionInput!) { reverseTransaction(input: $input) { transaction { id status version } errors { __typename ... on Error { code message } ... on ConcurrencyConflictError { currentVersion } } } }"];
/**
 * The graphql function is used to parse GraphQL queries into a document that can be used by GraphQL clients.
 */
export function graphql(source: "mutation AdjustTransaction($input: AdjustTransactionInput!) { adjustTransaction(input: $input) { transaction { id status version } errors { __typename ... on Error { code message } ... on ConcurrencyConflictError { currentVersion } } } }"): (typeof documents)["mutation AdjustTransaction($input: AdjustTransactionInput!) { adjustTransaction(input: $input) { transaction { id status version } errors { __typename ... on Error { code message } ... on ConcurrencyConflictError { currentVersion } } } }"];
/**
 * The graphql function is used to parse GraphQL queries into a document that can be used by GraphQL clients.
 */
export function graphql(source: "mutation ReclassifyTransaction($input: ReclassifyTransactionInput!) { reclassifyTransaction(input: $input) { transaction { id version } errors { __typename ... on Error { code message } ... on ConcurrencyConflictError { currentVersion } } } }"): (typeof documents)["mutation ReclassifyTransaction($input: ReclassifyTransactionInput!) { reclassifyTransaction(input: $input) { transaction { id version } errors { __typename ... on Error { code message } ... on ConcurrencyConflictError { currentVersion } } } }"];
/**
 * The graphql function is used to parse GraphQL queries into a document that can be used by GraphQL clients.
 */
export function graphql(source: "mutation UpdateTransaction($input: UpdateTransactionInput!) { updateTransaction(input: $input) { transaction { id version } errors { __typename ... on Error { code message } ... on ConcurrencyConflictError { currentVersion } } } }"): (typeof documents)["mutation UpdateTransaction($input: UpdateTransactionInput!) { updateTransaction(input: $input) { transaction { id version } errors { __typename ... on Error { code message } ... on ConcurrencyConflictError { currentVersion } } } }"];
/**
 * The graphql function is used to parse GraphQL queries into a document that can be used by GraphQL clients.
 */
export function graphql(source: "\n  query Transactions($filter: TransactionFilterInput, $after: String) {\n    transactions(filter: $filter, first: 50, after: $after, orderBy: { field: DATE, descending: true }) {\n      edges { node {\n        id type status description amount netAmount dueDate settlementDate competenceDate isOverdue origin currency\n        account { id name } destinationAccount { id name } category { id name }\n      } }\n      pageInfo { hasNextPage endCursor }\n    }\n  }\n"): (typeof documents)["\n  query Transactions($filter: TransactionFilterInput, $after: String) {\n    transactions(filter: $filter, first: 50, after: $after, orderBy: { field: DATE, descending: true }) {\n      edges { node {\n        id type status description amount netAmount dueDate settlementDate competenceDate isOverdue origin currency\n        account { id name } destinationAccount { id name } category { id name }\n      } }\n      pageInfo { hasNextPage endCursor }\n    }\n  }\n"];

export function graphql(source: string) {
  return (documents as any)[source] ?? {};
}

export type DocumentType<TDocumentNode extends DocumentNode<any, any>> = TDocumentNode extends DocumentNode<  infer TType,  any>  ? TType  : never;