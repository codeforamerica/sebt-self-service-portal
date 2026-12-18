import { act, render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import { SitewideBanner, type SitewideBannerProps } from './SitewideBanner'
import type { SitewideBannerState } from './types'

const mockLanguage = vi.hoisted(() => ({ value: 'en' }))
const CONTENT: Record<string, string> = vi.hoisted(() => ({}))
const STORAGE_KEY = 'testBannerDismissed'
const REGION_LABEL = 'Site alert'

vi.mock('react-i18next', () => ({
  useTranslation: () => ({
    t: (key: string) => CONTENT[key] ?? key,
    i18n: {
      language: mockLanguage.value,
      exists: (key: string) => key in CONTENT
    }
  })
}))

function banner(overrides: Partial<SitewideBannerState> = {}): SitewideBannerState {
  return { enabled: true, message: {}, ...overrides }
}

function renderBanner(
  state: SitewideBannerState | null,
  props: Partial<SitewideBannerProps> = {}
) {
  const element = (nextState: SitewideBannerState | null, nextProps = props) => (
    <>
      <main
        id="main-content"
        tabIndex={-1}
      />
      <SitewideBanner
        banner={nextState}
        pathname="/"
        dismissStorageKey={STORAGE_KEY}
        {...nextProps}
      />
    </>
  )
  const view = render(element(state))
  return {
    ...view,
    rerenderWith: (nextState: SitewideBannerState | null, nextProps = props) =>
      view.rerender(element(nextState, nextProps))
  }
}

function getBanner() {
  return screen.getByRole('region', { name: REGION_LABEL })
}

function queryBanner() {
  return screen.queryByRole('region', { name: REGION_LABEL })
}

describe('SitewideBanner', () => {
  beforeEach(() => {
    CONTENT.sheetCopy = 'Sheet copy.'
    CONTENT.alertLabel = REGION_LABEL
    window.sessionStorage.clear()
  })

  afterEach(() => {
    mockLanguage.value = 'en'
    for (const key of Object.keys(CONTENT)) {
      delete CONTENT[key]
    }
    vi.restoreAllMocks()
  })

  it('renders nothing without banner state', () => {
    const { container } = renderBanner(null)
    expect(container.querySelector('.usa-alert')).toBeNull()
  })

  it('renders nothing when disabled', () => {
    renderBanner(banner({ enabled: false, message: { en: 'Override' } }), {
      contentKey: 'sheetCopy'
    })
    expect(queryBanner()).toBeNull()
  })

  it('renders the override in the active language', () => {
    mockLanguage.value = 'es'
    renderBanner(banner({ message: { en: 'Override', es: 'Anulacion' } }), {
      contentKey: 'sheetCopy'
    })
    expect(getBanner()).toHaveTextContent('Anulacion')
  })

  it('falls back to the content copy when there is no override', () => {
    renderBanner(banner(), { contentKey: 'sheetCopy' })
    expect(getBanner()).toHaveTextContent('Sheet copy.')
  })

  it('hides the banner when the content key is missing and there is no override', () => {
    vi.spyOn(console, 'warn').mockImplementation(() => {})
    renderBanner(banner(), { contentKey: 'absentKey' })
    expect(queryBanner()).toBeNull()
  })

  it('shows only overrides when no content key is given', () => {
    renderBanner(banner({ message: { en: 'Override' } }))
    expect(getBanner()).toHaveTextContent('Override')
  })

  it('defaults to the info variant with no top margin', () => {
    renderBanner(banner({ message: { en: 'Override' } }))
    expect(getBanner().querySelector('.usa-alert')).toHaveClass('usa-alert--info', 'margin-top-0')
  })

  it.each(['info', 'success', 'warning', 'error'] as const)('renders the %s variant', (type) => {
    renderBanner(banner({ type, message: { en: 'Override' } }))
    expect(getBanner().querySelector('.usa-alert')).toHaveClass(`usa-alert--${type}`)
  })

  it('is a labelled region read in page order, not an announced alert', () => {
    renderBanner(banner({ message: { en: 'Override' } }))
    expect(getBanner()).toHaveTextContent('Override')
    expect(screen.queryByRole('alert')).toBeNull()
  })

  it('leaves the region unlabelled when the label key is missing', () => {
    delete CONTENT.alertLabel
    renderBanner(banner({ message: { en: 'Override' } }))
    expect(screen.getByText('Override').closest('section')).not.toHaveAttribute('aria-label')
  })

  describe('close button', () => {
    beforeEach(() => {
      CONTENT.alertClose = 'Close banner'
    })

    it('shows when the banner is dismissible and the label exists', () => {
      renderBanner(banner({ dismissible: true, message: { en: 'Override' } }))
      expect(screen.getByRole('button', { name: 'Close banner' })).toBeInTheDocument()
    })

    it('is absent when the banner is not dismissible', () => {
      renderBanner(banner({ message: { en: 'Override' } }))
      expect(screen.queryByRole('button')).toBeNull()
    })

    it('is absent when the label key is missing', () => {
      delete CONTENT.alertClose
      renderBanner(banner({ dismissible: true, message: { en: 'Override' } }))
      expect(getBanner()).toHaveTextContent('Override')
      expect(screen.queryByRole('button')).toBeNull()
    })
  })

  describe('dismissing', () => {
    const state = banner({ dismissible: true, type: 'warning', message: { en: 'Override' } })

    beforeEach(() => {
      CONTENT.alertClose = 'Close banner'
    })

    async function dismiss() {
      await userEvent.click(screen.getByRole('button', { name: 'Close banner' }))
    }

    it('hides the banner, stores the fingerprint and focuses the main content', async () => {
      renderBanner(state)

      await dismiss()

      expect(queryBanner()).toBeNull()
      expect(window.sessionStorage.getItem(STORAGE_KEY)).toBe(
        JSON.stringify([{ en: 'Override' }, 'warning'])
      )
      expect(document.getElementById('main-content')).toHaveFocus()
    })

    it('stays hidden after a remount', async () => {
      const first = renderBanner(state)
      await dismiss()
      first.unmount()

      renderBanner(state)

      expect(queryBanner()).toBeNull()
    })

    it('fingerprints the configured message map with the default type', async () => {
      renderBanner(banner({ dismissible: true, message: { en: 'Override' } }))

      await dismiss()

      expect(window.sessionStorage.getItem(STORAGE_KEY)).toBe(
        JSON.stringify([{ en: 'Override' }, 'info'])
      )
    })

    it.each([
      ['message', banner({ ...state, message: { en: 'New copy' } })],
      ['type', banner({ ...state, type: 'error' })]
    ])('reappears when the %s changes', async (_name, changed) => {
      const view = renderBanner(state)
      await dismiss()

      view.rerenderWith(changed)

      expect(getBanner()).toBeInTheDocument()
    })

    it('stays hidden after a language change', async () => {
      const view = renderBanner(banner({ ...state, message: { en: 'Override', es: 'Anulacion' } }))
      await dismiss()

      mockLanguage.value = 'es'
      view.rerenderWith(banner({ ...state, message: { en: 'Override', es: 'Anulacion' } }))

      expect(queryBanner()).toBeNull()
    })

    it('neither breaks rendering nor dismissal when sessionStorage throws', async () => {
      vi.spyOn(Storage.prototype, 'getItem').mockImplementation(() => {
        throw new Error('storage unavailable')
      })
      vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
        throw new Error('storage unavailable')
      })

      renderBanner(state)
      expect(getBanner()).toBeInTheDocument()

      await act(async () => {
        await dismiss()
      })

      expect(queryBanner()).toBeNull()
      expect(document.getElementById('main-content')).toHaveFocus()
    })
  })

  describe('pages', () => {
    const state = (pages?: string[]) => banner({ message: { en: 'Override' }, pages })

    it('shows on a listed page', () => {
      renderBanner(state(['/login']), { pathname: '/login' })
      expect(getBanner()).toBeInTheDocument()
    })

    it('hides on a page that is not listed', () => {
      renderBanner(state(['/login']), { pathname: '/dashboard' })
      expect(queryBanner()).toBeNull()
    })

    it.each(['/login/', 'login'])('matches the config entry %j to /login', (entry) => {
      renderBanner(state([entry]), { pathname: '/login' })
      expect(getBanner()).toBeInTheDocument()
    })

    it('matches "/" only on the root page', () => {
      const root = renderBanner(state(['/']), { pathname: '/' })
      expect(getBanner()).toBeInTheDocument()
      root.unmount()

      renderBanner(state(['/']), { pathname: '/login' })
      expect(queryBanner()).toBeNull()
    })

    it('shows everywhere when pages is empty or missing', () => {
      const empty = renderBanner(state([]), { pathname: '/anywhere' })
      expect(getBanner()).toBeInTheDocument()
      empty.unmount()

      renderBanner(state(undefined), { pathname: '/anywhere' })
      expect(getBanner()).toBeInTheDocument()
    })
  })
})
