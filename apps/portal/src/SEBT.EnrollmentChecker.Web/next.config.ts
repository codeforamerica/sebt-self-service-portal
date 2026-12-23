import type { NextConfig } from 'next'
import path from 'path'
import { readCopiedStateAssets } from '../../../../packages/design-system/design/scripts/state-image-source.js'
import { CHECKER_DEFAULT_STATE } from './src/lib/checkerState'

// STATE selects the build's state. The `env` block below publishes it as
// NEXT_PUBLIC_STATE, overwriting any existing value — set both together, never
// NEXT_PUBLIC_STATE alone.
const state = process.env.STATE ?? CHECKER_DEFAULT_STATE
const basePath = process.env.BASE_PATH ?? ''

// @sebt/design-system is a workspace dependency installed into this package's local node_modules.
// __dirname is src/SEBT.EnrollmentChecker.Web/
const designSystemPath = path.resolve(__dirname, 'node_modules/@sebt/design-system')

if (process.env.BUILD_STANDALONE === 'true' && process.env.BUILD_STATIC === 'true') {
  throw new Error('BUILD_STANDALONE and BUILD_STATIC are mutually exclusive')
}

const nextConfig: NextConfig = {
  // Under aspire:all one server per state runs from this folder, so each needs its own build folder.
  distDir: process.env.NEXT_DIST_DIR || '.next',
  reactCompiler: true,
  basePath: basePath,
  transpilePackages: ['@sebt/design-system'],
  // Note: react-i18next is NOT in serverExternalPackages here (unlike the portal).
  // Instead, layout.tsx uses direct imports from @sebt/design-system subpaths to
  // avoid pulling react-i18next into the RSC server bundle via the barrel export.
  env: {
    NEXT_PUBLIC_STATE: state,
    NEXT_PUBLIC_BASE_PATH: basePath,
    SEBT_EXTERNAL_STATE_ASSETS: readCopiedStateAssets(__dirname),
  },
  experimental: {
    // @typescript/typescript6 (aliased as `typescript`) exposes tsc6, not tsc.
    // Next's default CLI mode looks for typescript/bin/tsc; use the TS 6 API until
    // typescript-eslint supports TS 7.1. CI `pnpm typecheck` still uses TS 7 via @typescript/native.
    useTypeScriptCli: false,
    // Use our custom sass-loader configuration instead of built-in
    turbopackUseBuiltinSass: false
  },
  /* SASS Configuration for USWDS */
  sassOptions: {
    implementation: 'sass-embedded',
    includePaths: [
      path.join(designSystemPath, 'design/sass'),
      path.join(__dirname, 'node_modules/@uswds/uswds/packages'),
      path.join(__dirname, 'node_modules')
    ]
  },
  /* Turbopack configuration for USWDS SASS imports */
  turbopack: {
    rules: {
      '*.scss': {
        loaders: [{
          loader: 'sass-loader',
          options: {
            implementation: 'sass-embedded',
            sassOptions: {
              loadPaths: [
                path.join(designSystemPath, 'design/sass'),
                path.join(__dirname, 'node_modules/@uswds/uswds/packages'),
                path.join(__dirname, 'node_modules')
              ]
            }
          }
        }],
        as: '*.css'
      }
    }
  },
  /* Webpack configuration — ensures a single React instance when @sebt/design-system
   * is processed via transpilePackages (avoids "createContext is not a function" errors
   * caused by duplicate React copies from the design-system's own node_modules). */
  webpack: (config) => {
    config.resolve.alias = {
      ...config.resolve.alias,
      react: path.resolve(__dirname, 'node_modules/react'),
      'react-dom': path.resolve(__dirname, 'node_modules/react-dom')
    }
    return config
  },
  // Standalone output for Docker/SSR deployments
  ...(process.env.BUILD_STANDALONE === 'true' && { output: 'standalone' as const }),
  // Static export for S3/CloudFront SSG deployments
  ...(process.env.BUILD_STATIC === 'true' && { output: 'export' as const }),
  poweredByHeader: false,
  reactStrictMode: true
}

export default nextConfig
