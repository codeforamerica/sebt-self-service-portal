import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { act, render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import amDcValidation from '@/content/locales/am/dc/validation.json'
import enDcValidation from '@/content/locales/en/dc/validation.json'
import esDcValidation from '@/content/locales/es/dc/validation.json'
import type { Address } from '@/features/household/api'
import type { RuntimeConfig } from '@/lib/runtime-config'
import { server } from '@/mocks/server'
import { RuntimeConfigProvider } from '@/providers'
import { makeRuntimeConfig } from '@/test-utils/runtime-config'
import { AnalyticsEvents } from '@sebt/analytics'
import type { StateCode, StateConfig } from '@sebt/design-system'
import { i18n } from '@sebt/design-system/client'

import { AddressFlowProvider } from '../../context'
import { AddressForm } from './AddressForm'

const mockPush = vi.fn()
const mockSetPageData = vi.fn()
const mockTrackEvent = vi.fn()

vi.mock('@sebt/analytics', async (importOriginal) => {
  const actual = await importOriginal<typeof import('@sebt/analytics')>()
  return {
    ...actual,
    useDataLayer: () => ({
      setPageData: mockSetPageData,
      trackEvent: mockTrackEvent,
      pageLoad: vi.fn(),
      setPageCategory: vi.fn(),
      setPageAttribute: vi.fn(),
      setUserData: vi.fn(),
      setUserProfile: vi.fn(),
      get: vi.fn()
    })
  }
})

vi.mock('next/navigation', () => ({
  useRouter: () => ({
    push: mockPush
  }),
  usePathname: () => '/profile/address',
  useSearchParams: () => new URLSearchParams()
}))

type AddressSettings = StateConfig['address']
let addressOverride: Partial<AddressSettings> = {}
let mockState = 'dc'
vi.mock('@sebt/design-system', async (importOriginal) => {
  const actual = await importOriginal<typeof import('@sebt/design-system')>()
  return {
    ...actual,
    getState: () => mockState,
    getStateConfig: (state: StateCode) => {
      const config = actual.getStateConfig(state)
      return { ...config, address: { ...config.address, ...addressOverride } }
    },
    getStateLinks: () => ({
      help: { faqs: '#', contactUs: 'https://test.example/contact' },
      footer: {
        publicNotifications: '#',
        accessibility: '#',
        privacyAndSecurity: '#',
        googleTranslateDisclaimer: '#',
        about: '#',
        termsAndConditions: '#'
      },
      external: { contactUsAssistance: '#' }
    })
  }
})

function createTestQueryClient() {
  return new QueryClient({
    defaultOptions: {
      queries: { retry: false },
      mutations: { retry: false }
    }
  })
}

// Browser-facing config now arrives through RuntimeConfigProvider, so tests that
// need a vendor key enabled pass it here instead of stubbing an env var.
function renderForm(initialAddress: Address | null = null, config: Partial<RuntimeConfig> = {}) {
  const queryClient = createTestQueryClient()
  const user = userEvent.setup()
  return {
    user,
    ...render(
      <RuntimeConfigProvider config={makeRuntimeConfig(config)}>
        <QueryClientProvider client={queryClient}>
          <AddressFlowProvider>
            <AddressForm initialAddress={initialAddress} />
          </AddressFlowProvider>
        </QueryClientProvider>
      </RuntimeConfigProvider>
    )
  }
}

/** Helpers to find address form fields by accessible name. */
function getStreetInput() {
  return (
    screen.queryByRole('combobox', { name: /^street address(?! line)/i }) ??
    screen.getByRole('textbox', { name: /^street address(?! line)/i })
  )
}
function getLine2Input() {
  return screen.getByRole('textbox', { name: /street address line 2/i })
}
function getCityInput() {
  return screen.getByRole('textbox', { name: /city/i })
}
function getStateSelect() {
  return screen.getByRole('combobox', { name: /state or territory/i })
}
function getPostalInput() {
  return screen.getByRole('textbox', { name: /zip code/i })
}

const LONG_STREET = '1234567890 Northeast Pennsylvania Ave NW'

// Stand-in texts keep assertions independent of the content sheet's wording.
async function withStreetLengthTexts(
  texts: { validationStreetAddress: string; alertBody: string },
  run: () => Promise<void>
) {
  const original = structuredClone(i18n.getResourceBundle('en', 'confirmInfo')) as Record<
    string,
    string
  >
  i18n.removeResourceBundle('en', 'confirmInfo')
  i18n.addResourceBundle('en', 'confirmInfo', { ...original, ...texts }, true, true)
  try {
    await run()
  } finally {
    i18n.removeResourceBundle('en', 'confirmInfo')
    i18n.addResourceBundle('en', 'confirmInfo', original, true, true)
  }
}

function answerTooLong(maxStreetAddressLength?: number) {
  const counter = { requests: 0 }
  server.use(
    http.put('/api/household/address', () => {
      counter.requests += 1
      return HttpResponse.json(
        {
          status: 'invalid',
          reason: 'too_long',
          message: 'Enter a street address shorter than 30 characters.',
          ...(maxStreetAddressLength === undefined ? {} : { maxStreetAddressLength })
        },
        { status: 422 }
      )
    })
  )
  return counter
}

async function submitLongStreet(user: ReturnType<typeof userEvent.setup>) {
  await user.type(getStreetInput(), LONG_STREET)
  await user.type(getPostalInput(), '20001')
  await user.click(screen.getByRole('button', { name: /continue/i }))
}

describe('AddressForm', () => {
  beforeEach(() => {
    mockPush.mockClear()
    mockSetPageData.mockClear()
    mockTrackEvent.mockClear()
    mockState = 'dc'
    addressOverride = {}

    // Portal target for site-level alerts
    let siteAlerts = document.getElementById('site-alerts')
    if (!siteAlerts) {
      siteAlerts = document.createElement('div')
      siteAlerts.id = 'site-alerts'
      document.body.appendChild(siteAlerts)
    }
    siteAlerts.innerHTML = ''
  })

  // --- Error language switching (DC-454) ---

  describe('Error language switching (DC-454)', () => {
    // The i18n instance is a shared singleton; reset to English after each test.
    afterEach(async () => {
      await act(async () => {
        await i18n.changeLanguage('en')
      })
    })

    it('re-translates field validation errors across all DC languages', async () => {
      const { user } = renderForm()

      // Submitting an empty form flags every required field. The errors are stored as
      // { ns, key } descriptors and resolved at render, so a language switch re-translates
      // them without re-submitting. Assert against the locale JSON for each DC language.
      await user.click(screen.getByRole('button', { name: /continue/i }))
      expect((await screen.findAllByText(enDcValidation.required)).length).toBeGreaterThan(0)

      await act(async () => {
        await i18n.changeLanguage('es')
      })
      expect((await screen.findAllByText(esDcValidation.required)).length).toBeGreaterThan(0)

      await act(async () => {
        await i18n.changeLanguage('am')
      })
      expect((await screen.findAllByText(amDcValidation.required)).length).toBeGreaterThan(0)
      expect(screen.queryAllByText(enDcValidation.required)).toHaveLength(0)
    })
  })

  // --- Field rendering ---

  it('renders all required fields', () => {
    renderForm()

    expect(getStreetInput()).toBeInTheDocument()
    expect(getCityInput()).toBeInTheDocument()
    expect(getStateSelect()).toBeInTheDocument()
    expect(getPostalInput()).toBeInTheDocument()
  })

  it('renders street address line 2 as optional', () => {
    renderForm()

    const line2 = getLine2Input()
    expect(line2).toBeInTheDocument()
    expect(line2).not.toHaveAttribute('aria-required', 'true')
  })

  it('names the address fieldset group for assistive tech', () => {
    renderForm()

    const group = screen.getByRole('group', { name: 'Tell us where to safely send your mail' })
    expect(group.querySelector('legend')).toHaveClass('usa-sr-only')
  })

  // --- State-specific defaults ---

  it('shows quadrant hint for DC', () => {
    mockState = 'dc'
    renderForm()

    expect(screen.getByText(/include direction/i)).toBeInTheDocument()
  })

  it('does not show quadrant hint for CO', () => {
    mockState = 'co'
    renderForm()

    expect(screen.queryByText(/include direction/i)).not.toBeInTheDocument()
  })

  it('pre-fills city as Washington for DC', () => {
    mockState = 'dc'
    renderForm()

    expect(getCityInput()).toHaveValue('Washington')
  })

  it('leaves city empty for CO', () => {
    mockState = 'co'
    renderForm()

    expect(getCityInput()).toHaveValue('')
  })

  it('pre-fills state as DC for DC', () => {
    mockState = 'dc'
    renderForm()

    expect(getStateSelect()).toHaveValue('DC')
  })

  it('pre-fills state as CO for CO', () => {
    mockState = 'co'
    renderForm()

    expect(getStateSelect()).toHaveValue('CO')
  })

  describe('defaultCity and defaultState settings', () => {
    it('pre-fills the city from defaultCity', () => {
      mockState = 'co'
      addressOverride = { defaultCity: 'Springfield' }
      renderForm()

      expect(getCityInput()).toHaveValue('Springfield')
    })

    it('leaves the city empty when defaultCity is empty', () => {
      mockState = 'dc'
      addressOverride = { defaultCity: '' }
      renderForm()

      expect(getCityInput()).toHaveValue('')
    })

    it('pre-selects the state from defaultState', () => {
      mockState = 'dc'
      addressOverride = { defaultState: 'IL' }
      renderForm()

      expect(getStateSelect()).toHaveValue('IL')
    })

    it('prefers initialAddress over the configured defaults', () => {
      mockState = 'dc'
      addressOverride = { defaultCity: 'Springfield', defaultState: 'IL' }
      renderForm({
        streetAddress1: '456 K St NW',
        city: 'Arlington',
        state: 'Virginia',
        postalCode: '22201'
      })

      expect(getCityInput()).toHaveValue('Arlington')
      expect(getStateSelect()).toHaveValue('VA')
    })
  })

  describe('showStreetAddressHint setting', () => {
    it('renders the street address hint when enabled', () => {
      mockState = 'co'
      addressOverride = { showStreetAddressHint: true }
      renderForm()

      expect(screen.getByText(/include direction/i)).toBeInTheDocument()
    })

    it('omits the street address hint when disabled', () => {
      mockState = 'dc'
      addressOverride = { showStreetAddressHint: false }
      renderForm()

      expect(screen.queryByText(/include direction/i)).not.toBeInTheDocument()
    })
  })

  // --- Pre-population from addressOnFile ---

  it('pre-populates all fields from initialAddress', () => {
    const address: Address = {
      streetAddress1: '456 K St NW',
      streetAddress2: 'Suite 200',
      city: 'Arlington',
      state: 'Virginia',
      postalCode: '22201'
    }
    renderForm(address)

    expect(getStreetInput()).toHaveValue('456 K St NW')
    expect(getLine2Input()).toHaveValue('Suite 200')
    expect(getCityInput()).toHaveValue('Arlington')
    expect(getStateSelect()).toHaveValue('VA')
    expect(getPostalInput()).toHaveValue('22201')
  })

  it('falls back to state defaults when initialAddress is null', () => {
    mockState = 'dc'
    renderForm(null)

    expect(getStreetInput()).toHaveValue('')
    expect(getCityInput()).toHaveValue('Washington')
    expect(getStateSelect()).toHaveValue('DC')
    expect(getPostalInput()).toHaveValue('')
  })

  it('resolves state abbreviation from backend to dropdown value', () => {
    mockState = 'dc'
    const address: Address = {
      streetAddress1: '123 Main St NW',
      city: 'Washington',
      state: 'DC',
      postalCode: '20001'
    }
    renderForm(address)

    expect(getStateSelect()).toHaveValue('DC')
  })

  it('resolves a non-home-state abbreviation to the correct code', () => {
    mockState = 'dc'
    const address: Address = {
      streetAddress1: '456 Charles St',
      city: 'Baltimore',
      state: 'MD',
      postalCode: '21201'
    }
    renderForm(address)

    // If this were fallback-only, it would show "DC" (DC portal default)
    expect(getStateSelect()).toHaveValue('MD')
  })

  it('uses state defaults for individual null fields in initialAddress', () => {
    mockState = 'dc'
    const address: Address = {
      streetAddress1: '789 H St NE',
      streetAddress2: null,
      city: null,
      state: null,
      postalCode: '20002'
    }
    renderForm(address)

    expect(getStreetInput()).toHaveValue('789 H St NE')
    expect(getLine2Input()).toHaveValue('')
    expect(getCityInput()).toHaveValue('Washington')
    expect(getStateSelect()).toHaveValue('DC')
    expect(getPostalInput()).toHaveValue('20002')
  })

  // --- Validation ---

  it('shows errors when required fields are empty', async () => {
    mockState = 'co'
    const { user } = renderForm()

    const submitButton = screen.getByRole('button', { name: /continue/i })
    await user.click(submitButton)

    const errorMessages = screen.getAllByRole('alert')
    expect(errorMessages.length).toBeGreaterThanOrEqual(1)
  })

  // --- Street length: the API holds the limit, the form holds none ---

  it('sends a street longer than 30 characters to the API and moves on when it is accepted', async () => {
    let requests = 0
    server.use(
      http.put('/api/household/address', () => {
        requests += 1
        return HttpResponse.json({ status: 'valid' }, { status: 200 })
      })
    )

    const { user } = renderForm()
    await submitLongStreet(user)

    await waitFor(() => {
      expect(mockPush).toHaveBeenCalledWith('/profile/address/replacement-cards')
    })
    expect(requests).toBe(1)
    expect(document.querySelector('.usa-error-message')).not.toBeInTheDocument()
  })

  it('shows the limit the API sends in the field error and the banner', async () => {
    const api = answerTooLong(25)

    await withStreetLengthTexts(
      {
        validationStreetAddress: 'Street limit is {{limit}} characters.',
        alertBody: 'Address problem. The limit is {{limit}}.'
      },
      async () => {
        const { user } = renderForm()
        await submitLongStreet(user)

        await waitFor(() => {
          expect(document.querySelector('.usa-error-message')).toHaveTextContent(
            'Street limit is 25 characters.'
          )
        })
        expect(document.getElementById('site-alerts')).toHaveTextContent(
          'Address problem. The limit is 25.'
        )
        expect(api.requests).toBe(1)
      }
    )
  })

  it('shows street-length texts that have no placeholder unchanged', async () => {
    const api = answerTooLong(25)

    await withStreetLengthTexts(
      { validationStreetAddress: 'That street is too long.', alertBody: 'Address problem.' },
      async () => {
        const { user } = renderForm()
        await submitLongStreet(user)

        await waitFor(() => {
          expect(document.querySelector('.usa-error-message')).toHaveTextContent(
            'That street is too long.'
          )
        })
        expect(document.getElementById('site-alerts')).toHaveTextContent('Address problem.')
        expect(api.requests).toBe(1)
      }
    )
  })

  it('shows the general error when a too_long answer carries no limit', async () => {
    const api = answerTooLong()

    const { user } = renderForm()
    await submitLongStreet(user)

    await waitFor(() => {
      expect(screen.getByText(/an error occurred on our end/i)).toBeInTheDocument()
    })
    expect(api.requests).toBe(1)
    expect(document.querySelector('.usa-error-message')).not.toBeInTheDocument()
    expect(document.getElementById('site-alerts')).toBeEmptyDOMElement()
  })

  it('shows page-level error alert with contact link when backend rejects an unabbreviatable long address', async () => {
    const api = answerTooLong(30)

    const { user } = renderForm()
    await submitLongStreet(user)

    await waitFor(() => {
      const siteAlerts = document.getElementById('site-alerts')!
      expect(siteAlerts.textContent).toContain('issue with the address')
    })
    expect(api.requests).toBe(1)

    const siteAlerts = document.getElementById('site-alerts')!
    const contactLink = siteAlerts.querySelector('a.usa-link')
    expect(contactLink).toBeInTheDocument()
    expect(contactLink).toHaveTextContent(/contact us/i)
    expect(contactLink).toHaveAttribute('href', expect.stringContaining('contact'))
    expect(contactLink).toHaveAttribute('data-analytics-cta', 'address_form_contact_us_cta')
    expect(contactLink).toHaveAttribute('data-analytics-cta-destination-type', 'external_only')
  })

  it('removes the street-length banner on the next submit that is not too_long', async () => {
    let requests = 0
    server.use(
      http.put('/api/household/address', () => {
        requests += 1
        return requests === 1
          ? HttpResponse.json(
              { status: 'invalid', reason: 'too_long', maxStreetAddressLength: 30 },
              { status: 422 }
            )
          : HttpResponse.json({ status: 'valid' }, { status: 200 })
      })
    )

    const { user } = renderForm()
    await submitLongStreet(user)

    await waitFor(() => {
      expect(document.getElementById('site-alerts')).not.toBeEmptyDOMElement()
    })

    await user.clear(getStreetInput())
    await user.type(getStreetInput(), '123 Main St NW')
    await user.click(screen.getByRole('button', { name: /continue/i }))

    await waitFor(() => {
      expect(mockPush).toHaveBeenCalledWith('/profile/address/replacement-cards')
    })
    expect(document.getElementById('site-alerts')).toBeEmptyDOMElement()
    expect(document.querySelector('.usa-error-message')).not.toBeInTheDocument()
  })

  it('removes the street-length error and banner when the user edits the street', async () => {
    const api = answerTooLong(30)

    const { user } = renderForm()
    await submitLongStreet(user)

    await waitFor(() => {
      expect(document.getElementById('site-alerts')).not.toBeEmptyDOMElement()
    })

    await user.type(getStreetInput(), '{Backspace}')

    expect(document.getElementById('site-alerts')).toBeEmptyDOMElement()
    expect(document.querySelector('.usa-error-message')).not.toBeInTheDocument()
    expect(api.requests).toBe(1)
  })

  it('keeps a required-field error on the street while the user types', async () => {
    const { user } = renderForm()
    await user.click(screen.getByRole('button', { name: /continue/i }))

    await waitFor(() => {
      expect(document.querySelectorAll('.usa-error-message').length).toBeGreaterThan(0)
    })
    const errorsBeforeTyping = document.querySelectorAll('.usa-error-message').length

    await user.type(getStreetInput(), '1')

    expect(document.querySelectorAll('.usa-error-message')).toHaveLength(errorsBeforeTyping)
  })

  it('routes to Suggested Address when backend returns an abbreviation for a long DC street', async () => {
    server.use(
      http.put('/api/household/address', () => {
        return HttpResponse.json(
          {
            status: 'suggestion',
            reason: 'abbreviated',
            suggestedAddress: {
              streetAddress1: '1234 MLK JR Avenue SE',
              streetAddress2: null,
              city: 'Washington',
              state: 'DC',
              postalCode: '20020'
            },
            maxStreetAddressLength: 30
          },
          { status: 422 }
        )
      })
    )

    const { user } = renderForm()

    // 36 characters, over DC's limit of 30. The API shortens it to "1234 MLK JR Avenue SE".
    await user.type(getStreetInput(), '1234 Martin Luther King Jr Avenue SE')
    await user.clear(getPostalInput())
    await user.type(getPostalInput(), '20020')

    const submitButton = screen.getByRole('button', { name: /continue/i })
    await user.click(submitButton)

    await waitFor(() => {
      expect(mockPush).toHaveBeenCalledWith('/profile/address/suggested-address')
    })
  })

  it('shows ZIP format error for invalid postal code', async () => {
    const { user } = renderForm()

    await user.type(getStreetInput(), '123 Main St NW')
    await user.clear(getPostalInput())
    await user.type(getPostalInput(), 'ABCDE')

    const submitButton = screen.getByRole('button', { name: /continue/i })
    await user.click(submitButton)

    expect(
      screen.getByText(/provide a valid zip code with at least five numbers/i)
    ).toBeInTheDocument()
  })

  it('focuses error summary on validation failure', async () => {
    mockState = 'co'
    const { user } = renderForm()

    const submitButton = screen.getByRole('button', { name: /continue/i })
    await user.click(submitButton)

    await waitFor(() => {
      const errorSummary = screen.getByText(/please correct the errors/i)
      expect(errorSummary.closest('[tabindex="-1"]')).toHaveFocus()
    })
  })

  // --- Successful submission ---

  it('calls API and navigates on successful submission', async () => {
    const { user } = renderForm()

    await user.type(getStreetInput(), '123 Main St NW')
    await user.type(getPostalInput(), '20001')

    const submitButton = screen.getByRole('button', { name: /continue/i })
    await user.click(submitButton)

    await waitFor(() => {
      expect(mockPush).toHaveBeenCalledWith('/profile/address/replacement-cards')
    })
    expect(mockSetPageData).toHaveBeenCalledWith('address_update_status', 'success')
    expect(mockSetPageData).toHaveBeenCalledWith('error_code', null)
    expect(mockSetPageData).toHaveBeenCalledWith('address_state_category', 'home_state')
    expect(mockTrackEvent).toHaveBeenCalledWith(AnalyticsEvents.ADDRESS_UPDATE_SUBMIT)
    expect(mockTrackEvent).not.toHaveBeenCalledWith(AnalyticsEvents.ADDRESS_UPDATE_ERROR)
  })

  it('classifies an out-of-state address as out_of_state on a DC deployment', async () => {
    const { user } = renderForm()

    await user.type(getStreetInput(), '123 Main St NW')
    await user.type(getPostalInput(), '20001')
    await user.selectOptions(getStateSelect(), 'VA')

    await user.click(screen.getByRole('button', { name: /continue/i }))

    await waitFor(() => {
      expect(mockSetPageData).toHaveBeenCalledWith('address_state_category', 'out_of_state')
    })
    expect(mockTrackEvent).toHaveBeenCalledWith(AnalyticsEvents.ADDRESS_UPDATE_SUBMIT)
  })

  // --- Failed submission ---

  it('shows error alert on API failure', async () => {
    server.use(
      http.put('/api/household/address', () => {
        return HttpResponse.json({ error: 'Bad request' }, { status: 400 })
      })
    )

    const { user } = renderForm()

    await user.type(getStreetInput(), '123 Main St NW')
    await user.type(getPostalInput(), '20001')

    const submitButton = screen.getByRole('button', { name: /continue/i })
    await user.click(submitButton)

    await waitFor(() => {
      expect(screen.getByText(/an error occurred on our end/i)).toBeInTheDocument()
    })
    expect(mockSetPageData).toHaveBeenCalledWith('address_update_status', 'error')
    expect(mockSetPageData).toHaveBeenCalledWith('error_code', 'INVALID_INPUT')
    expect(mockTrackEvent).toHaveBeenCalledWith(AnalyticsEvents.ADDRESS_UPDATE_SUBMIT)
    expect(mockTrackEvent).toHaveBeenCalledWith(AnalyticsEvents.ADDRESS_UPDATE_ERROR)
  })

  // --- Client-side validation analytics ---

  it('reports TOO_LONG on the submit event, not as a client validation error, for an over-length street', async () => {
    const api = answerTooLong(30)
    const { user } = renderForm()

    await submitLongStreet(user)

    await waitFor(() => {
      expect(mockTrackEvent).toHaveBeenCalledWith(AnalyticsEvents.ADDRESS_UPDATE_SUBMIT)
    })
    expect(api.requests).toBe(1)
    expect(mockSetPageData).toHaveBeenCalledWith('error_code', 'TOO_LONG')
    expect(mockTrackEvent).not.toHaveBeenCalledWith(AnalyticsEvents.ADDRESS_UPDATE_VALIDATION_ERROR)
  })

  it('emits a validation error (REQUIRED, city) and makes no backend call for a missing city', async () => {
    const { user } = renderForm()

    await user.type(getStreetInput(), '123 Main St NW')
    await user.clear(getCityInput())
    await user.type(getPostalInput(), '20001')

    await user.click(screen.getByRole('button', { name: /continue/i }))

    await waitFor(() => {
      expect(mockTrackEvent).toHaveBeenCalledWith(AnalyticsEvents.ADDRESS_UPDATE_VALIDATION_ERROR)
    })
    expect(mockSetPageData).toHaveBeenCalledWith('error_code', 'REQUIRED')
    expect(mockSetPageData).toHaveBeenCalledWith('field_name', 'city')
    expect(mockTrackEvent).not.toHaveBeenCalledWith(AnalyticsEvents.ADDRESS_UPDATE_SUBMIT)
  })

  it('emits a validation error (INVALID_ZIP, postalCode) and makes no backend call for a bad ZIP', async () => {
    const { user } = renderForm()

    await user.type(getStreetInput(), '123 Main St NW')
    await user.type(getPostalInput(), 'abcde')

    await user.click(screen.getByRole('button', { name: /continue/i }))

    await waitFor(() => {
      expect(mockTrackEvent).toHaveBeenCalledWith(AnalyticsEvents.ADDRESS_UPDATE_VALIDATION_ERROR)
    })
    expect(mockSetPageData).toHaveBeenCalledWith('error_code', 'INVALID_ZIP')
    expect(mockSetPageData).toHaveBeenCalledWith('field_name', 'postalCode')
    expect(mockTrackEvent).not.toHaveBeenCalledWith(AnalyticsEvents.ADDRESS_UPDATE_SUBMIT)
  })

  // --- Back button ---

  it('navigates to dashboard when back button is clicked', async () => {
    const { user } = renderForm()

    const backButton = screen.getByRole('button', { name: /back/i })
    await user.click(backButton)

    expect(mockPush).toHaveBeenCalledWith('/dashboard')
  })

  // --- Autocomplete integration ---

  describe('with Smarty autocomplete enabled', () => {
    it('renders street address as a combobox when Smarty key is configured', () => {
      renderForm(null, { smartyEmbeddedKey: 'test-embedded-key' })
      expect(screen.getByRole('combobox', { name: /street address/i })).toBeInTheDocument()
    })

    it('populates all form fields when an autocomplete suggestion is selected', async () => {
      vi.useFakeTimers({ shouldAdvanceTime: true })
      server.use(
        http.get('https://us-autocomplete-pro.api.smarty.com/lookup', () =>
          HttpResponse.json({
            suggestions: [
              {
                street_line: '1600 Pennsylvania Ave NW',
                secondary: '',
                city: 'Washington',
                state: 'DC',
                zipcode: '20500',
                entries: 0
              }
            ]
          })
        )
      )

      const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime })
      const queryClient = createTestQueryClient()
      render(
        <RuntimeConfigProvider
          config={makeRuntimeConfig({ smartyEmbeddedKey: 'test-embedded-key' })}
        >
          <QueryClientProvider client={queryClient}>
            <AddressFlowProvider>
              <AddressForm initialAddress={null} />
            </AddressFlowProvider>
          </QueryClientProvider>
        </RuntimeConfigProvider>
      )

      const input = screen.getByRole('combobox', { name: /street address/i })

      await user.type(input, '1600 Penn')
      await vi.advanceTimersByTimeAsync(300)

      await waitFor(() =>
        expect(screen.getByRole('option', { name: /pennsylvania ave/i })).toBeInTheDocument()
      )
      await user.click(screen.getByRole('option', { name: /pennsylvania ave/i }))

      // Verify all fields were populated from the suggestion
      expect(getStreetInput()).toHaveValue('1600 Pennsylvania Ave NW')
      expect(getCityInput()).toHaveValue('Washington')
      expect(getStateSelect()).toHaveValue('DC')
      expect(getPostalInput()).toHaveValue('20500')

      vi.useRealTimers()
    })
  })

  it('renders street address as a plain textbox when Smarty key is not configured', () => {
    renderForm()
    expect(
      screen.queryByRole('combobox', { name: /^street address(?! line)/i })
    ).not.toBeInTheDocument()
    expect(screen.getByRole('textbox', { name: /^street address(?! line)/i })).toBeInTheDocument()
  })

  // --- Processing state (DC-594) ---

  describe('Processing state', () => {
    /** Holds the address update in flight until released, so isPending is observable. */
    function deferAddressResponse() {
      let release!: () => void
      const gate = new Promise<void>((resolve) => {
        release = resolve
      })
      server.use(
        http.put('/api/household/address', async () => {
          await gate
          return HttpResponse.json({ status: 'valid' }, { status: 200 })
        })
      )
      return () => release()
    }

    async function submitValidForm(user: ReturnType<typeof userEvent.setup>) {
      await user.type(getStreetInput(), '123 Main St NW')
      await user.type(getPostalInput(), '20001')
      await user.click(screen.getByRole('button', { name: 'Continue' }))
    }

    it('disables and fades the fields, disables both buttons, and announces while in flight', async () => {
      const release = deferAddressResponse()
      const { container, user } = renderForm()

      await submitValidForm(user)

      const submit = screen.getByRole('button', { name: 'Continue' })
      await waitFor(() => expect(submit).toHaveAttribute('aria-busy', 'true'))

      // The label stays plain "Continue"; no ellipsis mutation of the accessible name
      expect(screen.queryByText('Continue...')).not.toBeInTheDocument()
      expect(submit).toBeDisabled()
      expect(screen.getByRole('button', { name: /back/i })).toBeDisabled()

      expect(getStreetInput()).toBeDisabled()
      expect(getLine2Input()).toBeDisabled()
      expect(getCityInput()).toBeDisabled()
      expect(getStateSelect()).toBeDisabled()
      expect(getPostalInput()).toBeDisabled()

      const fieldset = container.querySelector('fieldset.usa-fieldset')
      expect(fieldset).toHaveClass('opacity-50')

      // One polite live region announces; the spinner itself is decorative
      const label = screen.getByText('Please wait')
      expect(label).toHaveClass('usa-sr-only')
      expect(label.closest('[role="status"]')).toHaveAttribute('aria-live', 'polite')
      const spinner = container.querySelector('.usa-spinner')
      expect(spinner).not.toBeNull()
      expect(spinner).toHaveAttribute('aria-hidden', 'true')

      release()
      await waitFor(() => {
        expect(mockPush).toHaveBeenCalledWith('/profile/address/replacement-cards')
      })
    })

    it('re-enables the form and clears the indicator when the update fails', async () => {
      server.use(
        http.put('/api/household/address', () =>
          HttpResponse.json({ error: 'Bad request' }, { status: 400 })
        )
      )
      const { container, user } = renderForm()

      await submitValidForm(user)

      await waitFor(() => {
        expect(screen.getByText(/an error occurred on our end/i)).toBeInTheDocument()
      })

      expect(getStreetInput()).not.toBeDisabled()
      expect(screen.getByRole('button', { name: 'Continue' })).not.toBeDisabled()
      expect(screen.getByRole('button', { name: /back/i })).not.toBeDisabled()
      expect(container.querySelector('fieldset.usa-fieldset')).not.toHaveClass('opacity-50')
      expect(screen.queryByText('Please wait')).not.toBeInTheDocument()
      expect(container.querySelector('.usa-spinner')).toBeNull()
    })
  })
})
