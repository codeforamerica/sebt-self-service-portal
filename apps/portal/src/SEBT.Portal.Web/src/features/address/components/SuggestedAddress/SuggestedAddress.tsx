'use client'

import { useRouter } from 'next/navigation'
import { useState } from 'react'
import { flushSync } from 'react-dom'
import { useTranslation } from 'react-i18next'

import { useDataLayer } from '@sebt/analytics'
import {
  Alert,
  Button,
  PageHeading,
  ProcessingFieldset,
  ProcessingIndicator,
  RequiredFieldsNote,
  getState,
  getStateConfig
} from '@sebt/design-system'

import { classifyAddressState, trackAddressUpdateSubmit } from '@/lib/analytics-helpers'

import { useUpdateAddress } from '../../api'
import type { AddressResponse, UpdateAddressRequest } from '../../api/schema'
import { useAddressFlow } from '../../context'

function toUpdateAddressRequestOrNull(
  address: AddressResponse | null | undefined
): UpdateAddressRequest | null {
  if (!address?.streetAddress1 || !address.city || !address.state || !address.postalCode) {
    return null
  }

  return {
    streetAddress1: address.streetAddress1,
    streetAddress2: address.streetAddress2 ?? undefined,
    city: address.city,
    state: address.state,
    postalCode: address.postalCode
  }
}

export function SuggestedAddress() {
  const { t } = useTranslation('confirmInfo')
  const { t: tCommon } = useTranslation('common')
  const { t: tDashboard } = useTranslation('dashboard')
  const router = useRouter()
  const currentState = getState()
  const updateAddress = useUpdateAddress()
  const { setPageData, trackEvent } = useDataLayer()
  const {
    validationResult,
    enteredAddress,
    setAddress,
    setValidationResult,
    clearValidationOutcome,
    continuePath,
    formPath
  } = useAddressFlow()
  const [submitError, setSubmitError] = useState<string | null>(null)

  const suggestionIsShortenedStreet = validationResult?.reason === 'abbreviated'
  const isAbbreviated =
    suggestionIsShortenedStreet && getStateConfig(currentState).address.showAbbreviatedNotice

  // Build the suggested address as UpdateAddressRequest shape
  const suggestedAddr: UpdateAddressRequest | null = validationResult?.suggestedAddress
    ? {
        streetAddress1: validationResult.suggestedAddress.streetAddress1 ?? '',
        streetAddress2: validationResult.suggestedAddress.streetAddress2 ?? undefined,
        city: validationResult.suggestedAddress.city ?? '',
        state: validationResult.suggestedAddress.state ?? '',
        postalCode: validationResult.suggestedAddress.postalCode ?? ''
      }
    : null

  const [selection, setSelection] = useState<'suggested' | 'entered'>('suggested')

  function selectOption(option: 'suggested' | 'entered') {
    setSelection(option)
    setSubmitError(null)
  }

  async function handleContinue() {
    const selectedAddress = selection === 'suggested' ? suggestedAddr : enteredAddress
    if (!selectedAddress) {
      return
    }

    setSubmitError(null)
    const addressStateCategory = classifyAddressState(selectedAddress.state, currentState)

    try {
      // A shortened street is the form the state accepts, so it is saved as sent. Verifying it
      // again can expand the name and bring back the same suggestion.
      const saveAsSent = selection === 'entered' || suggestionIsShortenedStreet
      const payload = saveAsSent
        ? { ...selectedAddress, acceptEnteredAddress: true }
        : selectedAddress

      const result = await updateAddress.mutateAsync(payload)
      trackAddressUpdateSubmit({ setPageData, trackEvent }, result, null, addressStateCategory)

      if (result.status === 'valid') {
        const saved = toUpdateAddressRequestOrNull(result.normalizedAddress) ?? selectedAddress
        flushSync(() => setAddress(saved))
        router.push(continuePath)
        return
      }

      const streetOverLimit = result.reason === 'too_long' || result.reason === 'abbreviated'
      if (selection === 'entered' && streetOverLimit && result.maxStreetAddressLength != null) {
        setSubmitError(t('validationStreetAddress', { limit: result.maxStreetAddressLength }))
        return
      }

      if (selection === 'suggested' && result.status === 'suggestion' && enteredAddress) {
        setValidationResult(result, enteredAddress)
      }
      setSubmitError(tDashboard('alertAddressUpdateError'))
    } catch (err) {
      trackAddressUpdateSubmit({ setPageData, trackEvent }, null, err, addressStateCategory)
      setSubmitError(tDashboard('alertAddressUpdateError'))
    }
  }

  function handleBack() {
    clearValidationOutcome()
    router.push(formPath)
  }

  // Use abbreviated copy when the street was shortened to fit the state's limit, suggested copy otherwise
  const title = isAbbreviated
    ? t('abbreviatedTitle', 'We abbreviated your address') // TODO remove fallback
    : t('suggestedTitle')
  const body = isAbbreviated
    ? t('abbreviatedBody1', 'We updated the street address to a format we can accept.') // TODO remove fallback
    : t('suggestedBody')

  // For abbreviated, show additional context about the street length limit
  const bodyDetail = isAbbreviated
    ? t('abbreviatedBody4', 'If the suggested address is correct, tap "Use suggested address".')
    : null

  // Labels for the radio group items
  const suggestedLabel = isAbbreviated
    ? t('abbreviatedBody2', 'Suggested address') // TODO remove fallback
    : tCommon('suggestedAddress')
  const enteredLabel = isAbbreviated
    ? t('abbreviatedBody3', 'Address you entered') // TODO remove fallback
    : tCommon('addressEntered')

  function formatAddress(addr: UpdateAddressRequest | null) {
    if (!addr) return null
    return (
      <div className="margin-top-05">
        <p className="margin-y-0">
          {addr.streetAddress1}
          {addr.streetAddress2 && (
            <>
              <br />
              {addr.streetAddress2}
            </>
          )}
          <br />
          {addr.city}, {addr.state} {addr.postalCode}
        </p>
      </div>
    )
  }

  return (
    <div className="grid-container maxw-tablet padding-top-4 padding-bottom-4">
      <PageHeading className="font-sans-xl text-primary">{title}</PageHeading>
      <p>{body}</p>
      {bodyDetail && <p>{bodyDetail}</p>}

      {submitError && (
        <Alert
          variant="error"
          slim
          className="margin-bottom-2"
        >
          {submitError}
        </Alert>
      )}

      <RequiredFieldsNote
        className="font-sans-3xs margin-bottom-0"
        text={tCommon('requiredFields')}
      />

      <ProcessingFieldset
        isProcessing={updateAddress.isPending}
        className="margin-top-3"
        legend={
          <>
            {t('suggestedLabelSelect')}
            <span className="text-error"> *</span>
          </>
        }
      >
        <div className="usa-radio margin-top-2">
          <input
            className="usa-radio__input"
            id="address-suggested"
            type="radio"
            name="address-selection"
            value="suggested"
            checked={selection === 'suggested'}
            onChange={() => selectOption('suggested')}
          />
          <label
            className="usa-radio__label"
            htmlFor="address-suggested"
          >
            <span className="text-bold">{suggestedLabel}</span>
            {formatAddress(suggestedAddr)}
          </label>
        </div>

        <div className="usa-radio margin-top-2">
          <input
            className="usa-radio__input"
            id="address-entered"
            type="radio"
            name="address-selection"
            value="entered"
            checked={selection === 'entered'}
            onChange={() => selectOption('entered')}
          />
          <label
            className="usa-radio__label"
            htmlFor="address-entered"
          >
            <span className="text-bold">{enteredLabel}</span>
            {formatAddress(enteredAddress)}
          </label>
        </div>
      </ProcessingFieldset>

      <div className="margin-top-3 display-flex flex-row flex-align-center gap-2">
        <Button
          variant="outline"
          type="button"
          onClick={handleBack}
          disabled={updateAddress.isPending}
        >
          {tCommon('back')}
        </Button>
        <Button
          type="button"
          onClick={handleContinue}
          isLoading={updateAddress.isPending}
        >
          {tCommon('continue')}
        </Button>
        <ProcessingIndicator
          isProcessing={updateAddress.isPending}
          label={tCommon('processing')}
        />
      </div>
    </div>
  )
}
