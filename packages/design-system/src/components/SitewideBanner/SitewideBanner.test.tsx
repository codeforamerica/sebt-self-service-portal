import { render, screen } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'

import { SitewideBanner } from './SitewideBanner'
import type { SitewideBannerState } from './types'

const mockLanguage = vi.hoisted(() => ({ value: 'en' }))
const CONTENT: Record<string, string> = { sheetCopy: 'Sheet copy.' }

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

describe('SitewideBanner', () => {
  afterEach(() => {
    mockLanguage.value = 'en'
    vi.restoreAllMocks()
  })

  it('renders nothing without banner state', () => {
    const { container } = render(<SitewideBanner banner={null} />)
    expect(container).toBeEmptyDOMElement()
  })

  it('renders nothing when disabled', () => {
    const { container } = render(
      <SitewideBanner
        banner={banner({ enabled: false, message: { en: 'Override' } })}
        contentKey="sheetCopy"
      />
    )
    expect(container).toBeEmptyDOMElement()
  })

  it('renders the override in the active language', () => {
    mockLanguage.value = 'es'
    render(
      <SitewideBanner
        banner={banner({ message: { en: 'Override', es: 'Anulacion' } })}
        contentKey="sheetCopy"
      />
    )
    expect(screen.getByRole('alert')).toHaveTextContent('Anulacion')
  })

  it('falls back to the content copy when there is no override', () => {
    render(
      <SitewideBanner
        banner={banner()}
        contentKey="sheetCopy"
      />
    )
    expect(screen.getByRole('alert')).toHaveTextContent('Sheet copy.')
  })

  it('hides the banner when the content key is missing and there is no override', () => {
    vi.spyOn(console, 'warn').mockImplementation(() => {})
    const { container } = render(
      <SitewideBanner
        banner={banner()}
        contentKey="absentKey"
      />
    )
    expect(container).toBeEmptyDOMElement()
  })

  it('shows only overrides when no content key is given', () => {
    render(<SitewideBanner banner={banner({ message: { en: 'Override' } })} />)
    expect(screen.getByRole('alert')).toHaveTextContent('Override')
  })

  it('defaults to the info variant with no top margin', () => {
    render(
      <SitewideBanner
        banner={banner({ message: { en: 'Override' } })}
      />
    )
    expect(screen.getByRole('alert')).toHaveClass('usa-alert--info', 'margin-top-0')
  })

  it.each(['info', 'success', 'warning', 'error'] as const)('renders the %s variant', (type) => {
    render(<SitewideBanner banner={banner({ type, message: { en: 'Override' } })} />)
    expect(screen.getByRole('alert')).toHaveClass(`usa-alert--${type}`)
  })
})
