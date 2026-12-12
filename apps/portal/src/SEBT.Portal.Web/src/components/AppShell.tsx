'use client'

import { OUTAGE_PATH, OutageGuard } from '@/components/OutageGuard'
import { SitewideBanner } from '@/components/SitewideBanner'
import { PageFocusProvider, type StateCode } from '@sebt/design-system'
import { Footer, Header, HelpSection } from '@sebt/design-system/client'
import { usePathname } from 'next/navigation'
import type { ReactNode } from 'react'

interface AppShellProps {
  children: ReactNode
  state: StateCode
}

/**
 * Renders the standard portal chrome (header, help, footer) on every route,
 * including the outage page. The sitewide banner is withheld on the outage route
 * to keep the maintenance presentation minimal.
 */
export function AppShell({ children, state }: AppShellProps) {
  const pathname = usePathname()
  const isOutagePage = pathname === OUTAGE_PATH

  return (
    <div className="display-flex flex-column minh-viewport">
      {!isOutagePage && <SitewideBanner />}
      <Header state={state} />
      <main
        id="main-content"
        className="flex-fill"
        tabIndex={-1}
      >
        <PageFocusProvider>
          <OutageGuard>{children}</OutageGuard>
        </PageFocusProvider>
      </main>
      <HelpSection state={state} />
      <Footer state={state} />
    </div>
  )
}
