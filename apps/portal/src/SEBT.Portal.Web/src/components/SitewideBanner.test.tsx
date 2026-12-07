import { i18n } from '@sebt/design-system/client'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { act, render, screen, waitFor } from '@testing-library/react'
import { http, HttpResponse } from 'msw'
import { afterEach, describe, expect, it, vi } from 'vitest'

import { server } from '@/mocks/server'

import { SitewideBanner } from './SitewideBanner'

// Must mirror useSitewideBanner's queryKey and polling cadence.
const QUERY_KEY = ['sitewideBanner']
const REFETCH_INTERVAL_MS = 60_000

function renderBanner() {
  const qc = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  const view = render(<SitewideBanner />, {
    wrapper: ({ children }) => <QueryClientProvider client={qc}>{children}</QueryClientProvider>
  })
  return { ...view, qc }
}

function mockBanner(body: object) {
  server.use(http.get('/api/features/sitewide-banner', () => HttpResponse.json(body)))
}

// A 4xx fails immediately; the hook retries server errors with backoff, which would
// outlast waitFor's default timeout.
function mockBannerFailure() {
  server.use(
    http.get('/api/features/sitewide-banner', () => new HttpResponse(null, { status: 404 }))
  )
}

// Asserting against the pending render proves nothing; wait for the query to settle first.
async function waitForSettled(qc: QueryClient, status: 'success' | 'error') {
  await waitFor(() => expect(qc.getQueryState(QUERY_KEY)?.status).toBe(status))
}

async function advanceOnePollCycle() {
  await act(async () => {
    await vi.advanceTimersByTimeAsync(REFETCH_INTERVAL_MS)
  })
}

describe('SitewideBanner (portal)', () => {
  afterEach(async () => {
    vi.useRealTimers()
    vi.restoreAllMocks()
    await act(async () => {
      await i18n.changeLanguage('en')
    })
  })

  it('renders nothing when the banner is disabled', async () => {
    mockBanner({ enabled: false, message: {}, type: 'info' })
    const { container, qc } = renderBanner()
    await waitForSettled(qc, 'success')
    expect(container).toBeEmptyDOMElement()
  })

  it('renders the configured override with its type', async () => {
    mockBanner({ enabled: true, message: { en: 'Override copy' }, type: 'success' })
    renderBanner()
    const alert = await screen.findByRole('alert')
    expect(alert).toHaveTextContent('Override copy')
    expect(alert).toHaveClass('usa-alert--success')
  })

  it('falls back to the content-sheet copy when there is no override', async () => {
    mockBanner({ enabled: true, message: {}, type: 'info' })
    renderBanner()
    expect(await screen.findByRole('alert')).toHaveTextContent('Benefits')
  })

  it('renders nothing and warns when the initial request fails', async () => {
    const warn = vi.spyOn(console, 'warn').mockImplementation(() => {})
    mockBannerFailure()
    const { container, qc } = renderBanner()
    await waitForSettled(qc, 'error')
    expect(container).toBeEmptyDOMElement()
    expect(warn.mock.calls.map((c) => String(c[0])).join('\n')).toMatch(/hiding banner/i)
  })

  it('keeps the last-known banner when a poll fails within the staleness tolerance', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true })
    vi.spyOn(console, 'warn').mockImplementation(() => {})
    mockBanner({ enabled: true, message: { en: 'Override copy' }, type: 'info' })
    const { qc } = renderBanner()
    expect(await screen.findByText('Override copy')).toBeInTheDocument()

    mockBannerFailure()
    await advanceOnePollCycle()
    await waitForSettled(qc, 'error')

    expect(screen.getByText('Override copy')).toBeInTheDocument()
  })

  it('hides the banner once poll failures outlast the staleness tolerance', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true })
    vi.spyOn(console, 'warn').mockImplementation(() => {})
    mockBanner({ enabled: true, message: { en: 'Override copy' }, type: 'info' })
    const { container, qc } = renderBanner()
    expect(await screen.findByText('Override copy')).toBeInTheDocument()

    mockBannerFailure()
    // Tolerance is five missed polls; the sixth failed poll crosses it.
    for (let cycle = 0; cycle < 6; cycle += 1) {
      await advanceOnePollCycle()
    }
    await waitForSettled(qc, 'error')

    await waitFor(() => expect(container).toBeEmptyDOMElement())
  })
})
