import { render, screen } from '@testing-library/react'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import { usePageFocusState } from '@sebt/design-system/src/components/ui/PageFocusProvider'

import { AppShell } from './AppShell'

const mockPathname = vi.fn(() => '/login')

vi.mock('next/navigation', () => ({
  usePathname: () => mockPathname()
}))

vi.mock('@/components/SitewideBanner', () => ({
  SitewideBanner: () => <div data-testid="sitewide-banner" />
}))

vi.mock('@/components/OutageGuard', () => ({
  OutageGuard: ({ children }: { children: React.ReactNode }) => <>{children}</>,
  OUTAGE_PATH: '/outage'
}))

vi.mock('@sebt/design-system/client', () => ({
  Header: () => <header data-testid="site-header" />,
  HelpSection: () => <section data-testid="help-section" />,
  Footer: () => <footer data-testid="site-footer" />
}))

describe('AppShell', () => {
  beforeEach(() => {
    mockPathname.mockReturnValue('/login')
  })

  it('renders portal chrome on normal routes', () => {
    render(
      <AppShell state="dc">
        <div>Portal page</div>
      </AppShell>
    )

    expect(screen.getByTestId('sitewide-banner')).toBeInTheDocument()
    expect(screen.getByTestId('site-header')).toBeInTheDocument()
    expect(screen.getByTestId('help-section')).toBeInTheDocument()
    expect(screen.getByTestId('site-footer')).toBeInTheDocument()
    expect(screen.getByText('Portal page')).toBeInTheDocument()
  })

  it('uses a sticky-footer layout so content shift does not move the footer', () => {
    render(
      <AppShell state="dc">
        <div>Portal page</div>
      </AppShell>
    )

    // The chrome wrapper is a full-viewport flex column; <main> fills the leftover
    // space (flex-fill) instead of being a fixed 100vh tall. This pins the footer
    // to the bottom of the viewport during the loading state, so content filling in
    // does not shift the footer (the DC-310 Cumulative Layout Shift fix), and lets
    // the page scroll naturally when content exceeds the viewport.
    const main = document.getElementById('main-content')
    expect(main).toHaveClass('flex-fill')
    expect(main).not.toHaveClass('minh-viewport')
    expect(main?.parentElement).toHaveClass('display-flex', 'flex-column', 'minh-viewport')
  })

  it('keeps full chrome on the outage route but drops the sitewide banner', () => {
    mockPathname.mockReturnValue('/outage')

    render(
      <AppShell state="dc">
        <div>Outage page</div>
      </AppShell>
    )

    expect(screen.getByTestId('site-header')).toBeInTheDocument()
    expect(screen.getByTestId('help-section')).toBeInTheDocument()
    expect(screen.getByTestId('site-footer')).toBeInTheDocument()
    expect(screen.queryByTestId('sitewide-banner')).not.toBeInTheDocument()
    expect(screen.getByText('Outage page')).toBeInTheDocument()
  })
})

describe('AppShell page focus', () => {
  function FocusProbe() {
    const state = usePageFocusState()
    return <div>{state ? 'focus state provided' : 'focus state missing'}</div>
  }

  it('makes the main landmark a programmatic focus target for the skip link', () => {
    render(
      <AppShell state="dc">
        <div>Portal page</div>
      </AppShell>
    )

    expect(document.getElementById('main-content')).toHaveAttribute('tabindex', '-1')
  })

  it('provides page focus state to the routed content', () => {
    render(
      <AppShell state="dc">
        <FocusProbe />
      </AppShell>
    )

    expect(screen.getByText('focus state provided')).toBeInTheDocument()
  })
})
