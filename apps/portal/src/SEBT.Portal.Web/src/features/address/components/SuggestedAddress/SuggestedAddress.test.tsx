import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import type { ReactNode } from 'react'
import { useEffect } from 'react'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import { server } from '@/mocks/server'
import { AnalyticsEvents } from '@sebt/analytics'
import type { StateCode, StateConfig } from '@sebt/design-system'
import { i18n } from '@sebt/design-system/client'

import type { AddressUpdateResponse, UpdateAddressRequest } from '../../api/schema'
import { AddressFlowProvider, useAddressFlow } from '../../context'
import { SuggestedAddress } from './SuggestedAddress'

const mockPush = vi.fn()
const mockBack = vi.fn()
const mockSetPageData = vi.fn()
const mockTrackEvent = vi.fn()

vi.mock('next/navigation', () => ({
  useRouter: () => ({
    push: mockPush,
    back: mockBack
  })
}))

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
    }
  }
})

// --- Test fixtures ---

const mockSuggested = {
  streetAddress1: '123 MLK Jr Ave NW',
  streetAddress2: null,
  city: 'Washington',
  state: 'DC',
  postalCode: '20001'
}

const mockEntered: UpdateAddressRequest = {
  streetAddress1: '123 Martin Luther King Jr Ave NW',
  city: 'Washington',
  state: 'District of Columbia',
  postalCode: '20001'
}

const mockValidationResult: AddressUpdateResponse = {
  status: 'suggestion',
  reason: 'abbreviated',
  suggestedAddress: mockSuggested
}

const mockSuggestionResult: AddressUpdateResponse = {
  status: 'suggestion',
  reason: 'corrected',
  suggestedAddress: mockSuggested
}

// --- Helpers ---

/**
 * Pre-populates the address flow context with a validation result and entered address
 * so SuggestedAddress has data to render.
 */
function ContextSetter({
  children,
  result,
  entered,
  formPath,
  continuePath
}: {
  children: ReactNode
  result: AddressUpdateResponse
  entered: UpdateAddressRequest
  formPath?: string
  continuePath?: string
}) {
  const { setValidationResult, setNavigationTargets } = useAddressFlow()
  useEffect(() => {
    setValidationResult(result, entered)
    if (formPath && continuePath) {
      setNavigationTargets({ formPath, continuePath })
    }
  }, []) // eslint-disable-line react-hooks/exhaustive-deps
  return <>{children}</>
}

/**
 * Renders current context state for test assertions. Allows tests to verify
 * whether validationResult was cleared or preserved after button clicks.
 */
function ContextInspector() {
  const { validationResult, address } = useAddressFlow()
  return (
    <div data-testid="context-inspector">
      <span data-testid="has-validation-result">{validationResult ? 'yes' : 'no'}</span>
      <span data-testid="has-address">{address ? 'yes' : 'no'}</span>
      <span data-testid="address-json">{address ? JSON.stringify(address) : ''}</span>
    </div>
  )
}

function renderSuggestedAddress(
  result: AddressUpdateResponse = mockSuggestionResult,
  entered: UpdateAddressRequest = mockEntered,
  {
    includeInspector = false,
    formPath,
    continuePath
  }: { includeInspector?: boolean; formPath?: string; continuePath?: string } = {}
) {
  const queryClient = new QueryClient({
    defaultOptions: {
      queries: { retry: false },
      mutations: { retry: false }
    }
  })
  const user = userEvent.setup()
  return {
    user,
    ...render(
      <QueryClientProvider client={queryClient}>
        <AddressFlowProvider>
          <ContextSetter
            result={result}
            entered={entered}
            {...(formPath ? { formPath } : {})}
            {...(continuePath ? { continuePath } : {})}
          >
            <SuggestedAddress />
            {includeInspector && <ContextInspector />}
          </ContextSetter>
        </AddressFlowProvider>
      </QueryClientProvider>
    )
  }
}

// A stand-in text keeps assertions independent of the content sheet's wording.
async function withStreetLengthText(text: string, run: () => Promise<void>) {
  const original = structuredClone(i18n.getResourceBundle('en', 'confirmInfo')) as Record<
    string,
    string
  >
  i18n.removeResourceBundle('en', 'confirmInfo')
  i18n.addResourceBundle(
    'en',
    'confirmInfo',
    { ...original, validationStreetAddress: text },
    true,
    true
  )
  try {
    await run()
  } finally {
    i18n.removeResourceBundle('en', 'confirmInfo')
    i18n.addResourceBundle('en', 'confirmInfo', original, true, true)
  }
}

function respondToAddressUpdate(body: AddressUpdateResponse, status = 422) {
  server.use(http.put('/api/household/address', () => HttpResponse.json(body, { status })))
}

describe('SuggestedAddress', () => {
  beforeEach(() => {
    mockPush.mockClear()
    mockBack.mockClear()
    mockSetPageData.mockClear()
    mockTrackEvent.mockClear()
    mockState = 'dc'
    addressOverride = {}
  })

  // --- Rendering (suggested variant) ---

  it('renders title and body text', () => {
    renderSuggestedAddress()

    expect(screen.getByRole('heading', { name: /check the address/i })).toBeInTheDocument()
    expect(screen.getByText(/we updated the address you entered/i)).toBeInTheDocument()
  })

  it('renders radio group with "Suggested address" pre-selected', () => {
    renderSuggestedAddress()

    const suggestedRadio = screen.getByRole('radio', { name: /suggested address/i })
    expect(suggestedRadio).toBeChecked()
  })

  it('shows suggested address details in the radio option', () => {
    renderSuggestedAddress()

    expect(screen.getByText(/123 MLK Jr Ave NW/)).toBeInTheDocument()
    expect(screen.getByText(/Washington, DC 20001/)).toBeInTheDocument()
  })

  it('shows entered address details in the radio option', () => {
    renderSuggestedAddress()

    expect(screen.getByText(/123 Martin Luther King Jr Ave NW/)).toBeInTheDocument()
    expect(screen.getByText(/Washington, District of Columbia 20001/)).toBeInTheDocument()
  })

  // --- Selection ---

  it('switches selection when "Address you entered" is clicked', async () => {
    const { user } = renderSuggestedAddress()

    const enteredRadio = screen.getByRole('radio', { name: /address you entered/i })
    await user.click(enteredRadio)

    expect(enteredRadio).toBeChecked()
    expect(screen.getByRole('radio', { name: /suggested address/i })).not.toBeChecked()
  })

  // --- Continue button ---

  it('calls setAddress with suggested address and navigates to replacement-cards', async () => {
    server.use(
      http.put('/api/household/address', async ({ request }) => {
        const body = (await request.json()) as UpdateAddressRequest
        expect(body).toMatchObject({
          streetAddress1: '123 MLK Jr Ave NW',
          city: 'Washington',
          state: 'DC',
          postalCode: '20001'
        })
        return HttpResponse.json({ status: 'valid' })
      })
    )

    const { user } = renderSuggestedAddress()

    const continueButton = screen.getByRole('button', { name: /continue/i })
    await user.click(continueButton)

    await waitFor(() => {
      expect(mockPush).toHaveBeenCalledWith('/profile/address/replacement-cards')
    })
  })

  it('calls API with acceptEnteredAddress when "Address you entered" is selected', async () => {
    server.use(
      http.put('/api/household/address', async ({ request }) => {
        const body = (await request.json()) as UpdateAddressRequest
        expect(body.acceptEnteredAddress).toBe(true)
        expect(body).toMatchObject({
          streetAddress1: '123 Martin Luther King Jr Ave NW',
          city: 'Washington',
          state: 'District of Columbia',
          postalCode: '20001'
        })
        return HttpResponse.json({
          status: 'valid',
          normalizedAddress: {
            streetAddress1: body.streetAddress1,
            streetAddress2: body.streetAddress2 ?? null,
            city: body.city,
            state: body.state,
            postalCode: body.postalCode
          }
        })
      })
    )

    const { user } = renderSuggestedAddress()

    const enteredRadio = screen.getByRole('radio', { name: /address you entered/i })
    await user.click(enteredRadio)

    const continueButton = screen.getByRole('button', { name: /continue/i })
    await user.click(continueButton)

    await waitFor(() => {
      expect(mockPush).toHaveBeenCalledWith('/profile/address/replacement-cards')
    })
  })

  it('navigates using context continuePath when configured', async () => {
    server.use(http.put('/api/household/address', () => HttpResponse.json({ status: 'valid' })))
    const { user } = renderSuggestedAddress(mockSuggestionResult, mockEntered, {
      formPath: '/cards/replace/address?case=SEBT-001',
      continuePath: '/cards/replace/confirm?case=SEBT-001'
    })

    const continueButton = screen.getByRole('button', { name: /continue/i })
    await user.click(continueButton)

    await waitFor(() => {
      expect(mockPush).toHaveBeenCalledWith('/cards/replace/confirm?case=SEBT-001')
    })
  })

  it('classifies a home-state suggested address as home_state on submit', async () => {
    server.use(http.put('/api/household/address', () => HttpResponse.json({ status: 'valid' })))
    const { user } = renderSuggestedAddress()

    await user.click(screen.getByRole('button', { name: /continue/i }))

    await waitFor(() => {
      expect(mockSetPageData).toHaveBeenCalledWith('address_state_category', 'home_state')
    })
    expect(mockTrackEvent).toHaveBeenCalledWith(AnalyticsEvents.ADDRESS_UPDATE_SUBMIT)
  })

  it('classifies an out-of-state suggested address as out_of_state on submit', async () => {
    server.use(http.put('/api/household/address', () => HttpResponse.json({ status: 'valid' })))
    const outOfStateResult: AddressUpdateResponse = {
      status: 'suggestion',
      reason: 'corrected',
      suggestedAddress: { ...mockSuggested, state: 'VA' }
    }
    const { user } = renderSuggestedAddress(outOfStateResult)

    await user.click(screen.getByRole('button', { name: /continue/i }))

    await waitFor(() => {
      expect(mockSetPageData).toHaveBeenCalledWith('address_state_category', 'out_of_state')
    })
    expect(mockTrackEvent).toHaveBeenCalledWith(AnalyticsEvents.ADDRESS_UPDATE_SUBMIT)
  })

  it('preserves validationResult in context when Continue is clicked (prevents FlowGuard race)', async () => {
    server.use(http.put('/api/household/address', () => HttpResponse.json({ status: 'valid' })))

    const { user } = renderSuggestedAddress(mockSuggestionResult, mockEntered, {
      includeInspector: true
    })

    const continueButton = screen.getByRole('button', { name: /continue/i })
    await user.click(continueButton)

    await waitFor(() => {
      // validationResult should still be present after Continue (not cleared)
      expect(screen.getByTestId('has-validation-result')).toHaveTextContent('yes')
      // address should now be set
      expect(screen.getByTestId('has-address')).toHaveTextContent('yes')
    })
  })

  it('stores normalized address from API response when suggested address is accepted', async () => {
    server.use(
      http.put('/api/household/address', () =>
        HttpResponse.json({
          status: 'valid',
          normalizedAddress: {
            streetAddress1: '123 MLK JR AVE NW',
            streetAddress2: null,
            city: 'WASHINGTON',
            state: 'DC',
            postalCode: '20001-0001'
          }
        })
      )
    )

    const { user } = renderSuggestedAddress(mockSuggestionResult, mockEntered, {
      includeInspector: true
    })

    const continueButton = screen.getByRole('button', { name: /continue/i })
    await user.click(continueButton)

    await waitFor(() => {
      expect(screen.getByTestId('has-address')).toHaveTextContent('yes')
      const contextData = JSON.parse(screen.getByTestId('address-json').textContent ?? '{}')
      expect(contextData.streetAddress1).toBe('123 MLK JR AVE NW')
      expect(contextData.city).toBe('WASHINGTON')
      expect(contextData.postalCode).toBe('20001-0001')
      expect(mockPush).toHaveBeenCalledWith('/profile/address/replacement-cards')
    })
  })

  it('stays on the page and shows the new suggestion when a suggested pick is answered with another suggestion', async () => {
    respondToAddressUpdate({
      status: 'suggestion',
      reason: 'suggested',
      suggestedAddress: {
        streetAddress1: '123 MLK JR AVE NW',
        streetAddress2: null,
        city: 'WASHINGTON',
        state: 'DC',
        postalCode: '20001-0001'
      }
    })

    const { user } = renderSuggestedAddress(mockSuggestionResult, mockEntered, {
      includeInspector: true
    })

    await user.click(screen.getByRole('button', { name: /continue/i }))

    await waitFor(() => {
      expect(
        screen.getByText(/there was an issue updating your mailing address/i)
      ).toBeInTheDocument()
    })
    expect(screen.getByText(/123 MLK JR AVE NW/)).toBeInTheDocument()
    expect(screen.getByText(/WASHINGTON, DC 20001-0001/)).toBeInTheDocument()
    expect(screen.getByTestId('has-address')).toHaveTextContent('no')
    expect(mockPush).not.toHaveBeenCalled()
  })

  it('sends acceptEnteredAddress when the shorter-street-name suggestion is picked', async () => {
    let sentBody: UpdateAddressRequest | undefined
    server.use(
      http.put('/api/household/address', async ({ request }) => {
        sentBody = (await request.json()) as UpdateAddressRequest
        return HttpResponse.json({ status: 'valid' })
      })
    )

    const { user } = renderSuggestedAddress(mockValidationResult, mockEntered)

    await user.click(screen.getByRole('button', { name: /continue/i }))

    await waitFor(() => {
      expect(mockPush).toHaveBeenCalledWith('/profile/address/replacement-cards')
    })
    expect(sentBody).toMatchObject({
      streetAddress1: '123 MLK Jr Ave NW',
      acceptEnteredAddress: true
    })
  })

  it('does not send acceptEnteredAddress when a normalization suggestion is picked', async () => {
    let sentBody: UpdateAddressRequest | undefined
    server.use(
      http.put('/api/household/address', async ({ request }) => {
        sentBody = (await request.json()) as UpdateAddressRequest
        return HttpResponse.json({ status: 'valid' })
      })
    )

    const { user } = renderSuggestedAddress(mockSuggestionResult, mockEntered)

    await user.click(screen.getByRole('button', { name: /continue/i }))

    await waitFor(() => {
      expect(mockPush).toHaveBeenCalledWith('/profile/address/replacement-cards')
    })
    expect(sentBody).toMatchObject({ streetAddress1: '123 MLK Jr Ave NW' })
    expect(sentBody?.acceptEnteredAddress).toBeUndefined()
  })

  it('stays on the page and shows the limit when the entered address is answered with too_long', async () => {
    respondToAddressUpdate({
      status: 'invalid',
      reason: 'too_long',
      message: 'Enter a street address shorter than 25 characters.',
      maxStreetAddressLength: 25
    })

    await withStreetLengthText('Street limit is {{limit}} characters.', async () => {
      const { user } = renderSuggestedAddress(mockValidationResult, mockEntered, {
        includeInspector: true
      })

      await user.click(screen.getByRole('radio', { name: /address you entered/i }))
      await user.click(screen.getByRole('button', { name: /continue/i }))

      await waitFor(() => {
        expect(screen.getByRole('alert')).toHaveTextContent('Street limit is 25 characters.')
      })
      expect(screen.getByTestId('has-address')).toHaveTextContent('no')
      expect(mockPush).not.toHaveBeenCalled()
    })
  })

  it('shows the limit and keeps the suggestion on screen when the entered address is answered with abbreviated', async () => {
    respondToAddressUpdate({
      status: 'suggestion',
      reason: 'abbreviated',
      suggestedAddress: { ...mockSuggested, streetAddress1: '123 OTHER SHORT NAME NW' },
      maxStreetAddressLength: 25
    })

    await withStreetLengthText('Street limit is {{limit}} characters.', async () => {
      const { user } = renderSuggestedAddress(mockValidationResult, mockEntered)

      await user.click(screen.getByRole('radio', { name: /address you entered/i }))
      await user.click(screen.getByRole('button', { name: /continue/i }))

      await waitFor(() => {
        expect(screen.getByRole('alert')).toHaveTextContent('Street limit is 25 characters.')
      })
      expect(screen.getByText(/123 MLK Jr Ave NW/)).toBeInTheDocument()
      expect(screen.queryByText(/123 OTHER SHORT NAME NW/)).not.toBeInTheDocument()
      expect(mockPush).not.toHaveBeenCalled()
    })
  })

  it('removes the street-length error when the user switches to the suggested address', async () => {
    respondToAddressUpdate({ status: 'invalid', reason: 'too_long', maxStreetAddressLength: 25 })

    const { user } = renderSuggestedAddress(mockValidationResult, mockEntered)

    await user.click(screen.getByRole('radio', { name: /address you entered/i }))
    await user.click(screen.getByRole('button', { name: /continue/i }))

    await waitFor(() => {
      expect(screen.getByRole('alert')).toBeInTheDocument()
    })

    await user.click(screen.getByRole('radio', { name: /suggested address/i }))

    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
  })

  it('shows street-length text that has no placeholder unchanged', async () => {
    respondToAddressUpdate({ status: 'invalid', reason: 'too_long', maxStreetAddressLength: 25 })

    await withStreetLengthText('That street is too long.', async () => {
      const { user } = renderSuggestedAddress(mockValidationResult, mockEntered)

      await user.click(screen.getByRole('radio', { name: /address you entered/i }))
      await user.click(screen.getByRole('button', { name: /continue/i }))

      await waitFor(() => {
        expect(screen.getByRole('alert')).toHaveTextContent('That street is too long.')
      })
    })
  })

  it('shows the general error when a too_long answer carries no limit', async () => {
    respondToAddressUpdate({ status: 'invalid', reason: 'too_long' })

    await withStreetLengthText('Street limit is {{limit}} characters.', async () => {
      const { user } = renderSuggestedAddress(mockValidationResult, mockEntered)

      await user.click(screen.getByRole('radio', { name: /address you entered/i }))
      await user.click(screen.getByRole('button', { name: /continue/i }))

      await waitFor(() => {
        expect(screen.getByRole('alert')).toHaveTextContent(
          /there was an issue updating your mailing address/i
        )
      })
      expect(mockPush).not.toHaveBeenCalled()
    })
  })

  it('reports TOO_LONG on the submit event when the entered address is too long', async () => {
    respondToAddressUpdate({ status: 'invalid', reason: 'too_long', maxStreetAddressLength: 30 })

    const { user } = renderSuggestedAddress(mockValidationResult, mockEntered)

    await user.click(screen.getByRole('radio', { name: /address you entered/i }))
    await user.click(screen.getByRole('button', { name: /continue/i }))

    await waitFor(() => {
      expect(mockSetPageData).toHaveBeenCalledWith('error_code', 'TOO_LONG')
    })
    expect(mockTrackEvent).toHaveBeenCalledWith(AnalyticsEvents.ADDRESS_UPDATE_SUBMIT)
  })

  it('shows an error and stays on the page when persisting the suggested address fails', async () => {
    server.use(
      http.put('/api/household/address', () =>
        HttpResponse.json({ error: 'Bad request' }, { status: 400 })
      )
    )

    const { user } = renderSuggestedAddress()

    const continueButton = screen.getByRole('button', { name: /continue/i })
    await user.click(continueButton)

    await waitFor(() => {
      expect(
        screen.getByText(/there was an issue updating your mailing address/i)
      ).toBeInTheDocument()
    })
    expect(mockPush).not.toHaveBeenCalled()
  })

  // --- Back button ---

  it('navigates to /profile/address when back button is clicked', async () => {
    const { user } = renderSuggestedAddress()

    const backButton = screen.getByRole('button', { name: /back/i })
    await user.click(backButton)

    expect(mockPush).toHaveBeenCalledWith('/profile/address')
  })

  it('back button uses context formPath when configured', async () => {
    const { user } = renderSuggestedAddress(mockSuggestionResult, mockEntered, {
      formPath: '/cards/replace/address?case=SEBT-001',
      continuePath: '/cards/replace/confirm?case=SEBT-001'
    })

    const backButton = screen.getByRole('button', { name: /back/i })
    await user.click(backButton)

    expect(mockPush).toHaveBeenCalledWith('/cards/replace/address?case=SEBT-001')
  })

  // --- DC abbreviated variant ---

  it('renders abbreviated copy when reason is "abbreviated" and state is DC', () => {
    mockState = 'dc'
    renderSuggestedAddress(mockValidationResult, mockEntered)

    expect(
      screen.getByText(/we updated the street address to a format we can accept/i)
    ).toBeInTheDocument()
  })

  it('does not render abbreviated copy when state is not DC', () => {
    mockState = 'co'
    renderSuggestedAddress(mockValidationResult, mockEntered)

    // Should show the standard suggested body, not the abbreviated one
    expect(screen.getByText(/we updated the address you entered/i)).toBeInTheDocument()
    expect(
      screen.queryByText(/we updated the street address to a format we can accept/i)
    ).not.toBeInTheDocument()
  })

  describe('showAbbreviatedNotice setting', () => {
    const abbreviatedCopy = /we updated the street address to a format we can accept/i

    it('shows the abbreviated notice when enabled', () => {
      mockState = 'co'
      addressOverride = { showAbbreviatedNotice: true }
      renderSuggestedAddress(mockValidationResult, mockEntered)

      expect(screen.getByText(abbreviatedCopy)).toBeInTheDocument()
    })

    it('hides the abbreviated notice when disabled', () => {
      mockState = 'dc'
      addressOverride = { showAbbreviatedNotice: false }
      renderSuggestedAddress(mockValidationResult, mockEntered)

      expect(screen.getByText(/we updated the address you entered/i)).toBeInTheDocument()
      expect(screen.queryByText(abbreviatedCopy)).not.toBeInTheDocument()
    })

    it('does not show the abbreviated notice for other reasons even when enabled', () => {
      mockState = 'dc'
      addressOverride = { showAbbreviatedNotice: true }
      renderSuggestedAddress(mockSuggestionResult, mockEntered)

      expect(screen.queryByText(abbreviatedCopy)).not.toBeInTheDocument()
    })
  })

  it('renders the radio group legend with required indicator', () => {
    renderSuggestedAddress()

    const group = screen.getByRole('group', { name: /select the address to use/i })
    const legend = group.querySelector('legend')
    expect(legend).toHaveClass('usa-legend')
    expect(legend).toHaveTextContent('*')
  })

  it('renders "Asterisks (*) indicate a required field" note', () => {
    renderSuggestedAddress()

    expect(screen.getByText(/asterisks .* indicate a required field/i)).toBeInTheDocument()
  })

  it('shows the processing state while the address update is in flight', async () => {
    let release!: () => void
    const gate = new Promise<void>((resolve) => {
      release = resolve
    })
    server.use(
      http.put('/api/household/address', async () => {
        await gate
        return HttpResponse.json({ status: 'valid' })
      })
    )

    const { container, user } = renderSuggestedAddress()

    const continueButton = screen.getByRole('button', { name: 'Continue' })
    await user.click(continueButton)

    await waitFor(() => expect(continueButton).toHaveAttribute('aria-busy', 'true'))

    // The label stays "Continue"; no dev-namespace "Loading..." swap
    expect(screen.queryByText('Loading...')).not.toBeInTheDocument()
    expect(continueButton).toBeDisabled()
    expect(screen.getByRole('button', { name: /back/i })).toBeDisabled()

    // Radios disable through the fieldset, which also fades
    for (const radio of screen.getAllByRole('radio')) {
      expect(radio).toBeDisabled()
    }
    expect(container.querySelector('fieldset.usa-fieldset')).toHaveClass('opacity-50')
    expect(screen.getByText('Please wait')).toHaveClass('usa-sr-only')

    release()
    await waitFor(() => expect(mockPush).toHaveBeenCalled())
  })
})
