import bundleAnalyzer from '@next/bundle-analyzer'
import type { NextConfig } from 'next'
import { readCopiedStateAssets } from '../../../../packages/design-system/design/scripts/state-image-source.js'
import { getRouteHeaders } from './src/lib/route-headers'

// Bundle analyzer configuration
const withBundleAnalyzer = bundleAnalyzer({
  enabled: process.env.ANALYZE === 'true'
})

const nextConfig: NextConfig = {
  // Under aspire:all one dev server per state runs from this folder, so each needs its own build folder.
  distDir: process.env.NEXT_DIST_DIR || '.next',
  // NOTE: @sebt/design-system is NOT in transpilePackages. Turbopack handles
  // TypeScript natively. Using transpilePackages caused the entire barrel to
  // be processed in the RSC layer, pulling in react-i18next's module-level
  // createContext() where it doesn't exist. The design-system barrel is split
  // into server-safe (index.ts) and client (client.ts) entry points instead.
  reactCompiler: true,
  env: {
    SEBT_EXTERNAL_STATE_ASSETS: readCopiedStateAssets(__dirname)
  },
  experimental: {
    // @typescript/typescript6 (aliased as `typescript`) exposes tsc6, not tsc.
    // Next's default CLI mode looks for typescript/bin/tsc; use the TS 6 API until
    // typescript-eslint supports TS 7.1. CI `pnpm typecheck` still uses TS 7 via @typescript/native.
    useTypeScriptCli: false,
    // Tree-shake the design-system barrel so importing a single export
    // doesn't pull in unrelated modules
    optimizePackageImports: ['@sebt/design-system']
  },
  // Standalone output for Docker/CI deployments only (set BUILD_STANDALONE=true)
  // Local dev uses standard output so `next start` serves public/ and static/ correctly
  ...(process.env.BUILD_STANDALONE === 'true' && { output: 'standalone' as const }),
  poweredByHeader: false,
  reactStrictMode: true,
  headers: getRouteHeaders,
  async redirects() {
    return [
      // Bots and stray links probe /index.html (a legacy SPA entry point the App
      // Router never serves); redirect to the homepage so these don't 404.
      // Temporary (307) so it isn't cached in clients' browsers and stays easy to change.
      { source: '/index.html', destination: '/', permanent: false }
    ]
  }
}

export default withBundleAnalyzer(nextConfig)
