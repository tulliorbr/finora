import type { CodegenConfig } from '@graphql-codegen/cli';

// Types are generated from the versioned SDL (SPEC-012 §1); CI fails when they are stale.
const config: CodegenConfig = {
  schema: '../backend/schema.graphql',
  documents: ['src/**/*.{ts,tsx}', '!src/gql/**/*'],
  ignoreNoDocuments: true,
  generates: {
    './src/gql/': {
      preset: 'client',
      presetConfig: { fragmentMasking: false },
      config: {
        useTypeImports: true,
        enumsAsTypes: true,
        strictScalars: true,
        scalars: { Decimal: 'string', LocalDate: 'string', DateTime: 'string', UUID: 'string', Long: 'string' },
      },
    },
    // Apollo's cache needs the interface/union map to match `... on Error` (SPEC-012 §5.1).
    './src/gql/possibleTypes.ts': {
      plugins: ['fragment-matcher'],
      config: { apolloClientVersion: 3, useExplicitTyping: true },
    },
  },
};

export default config;
