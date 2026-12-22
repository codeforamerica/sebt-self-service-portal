'use client'

import { getApplyHref } from '@/lib/applyHref'
import { getCheckerAssetPath } from '@/lib/checkerAssetPath'
import { allowsSequentialChecks, getFlowConfig } from '@/lib/flowConfig'
import { useApplyHref } from '@/lib/useApplyHref'
import { useEnrollmentSeason } from '@/lib/useEnrollmentSeason'
import Image from 'next/image'
import { useTranslation } from 'react-i18next'
import {
  CLOSED_CHECK_ANOTHER_BODY_KEY,
  CLOSED_NOT_ENROLLED_TITLE_KEY
} from '../copy/closedSeasonKeys'
import type { ChildCheckApiResponse } from '../schemas/enrollmentSchema'

import { RichText } from '@sebt/design-system'
import { PageHeading } from '@sebt/design-system/src/components/ui/PageHeading'
import { getState, getStateConfig } from '@sebt/design-system/src/lib/state'
import { mapApiStatus } from '../schemas/enrollmentSchema'
import { ApplicationAvailable } from './ApplicationAvailable'
import { CheckAnotherChildCard } from './CheckAnotherChildCard'
import { ChildResultCard } from './ChildResultCard'
import { EligibilityAccordion } from './EligibilityAccordion'
import { EnrolledSection } from './EnrolledSection'
import { NotEnrolledSection } from './NotEnrolledSection'

interface ResultsPageProps {
  results: ChildCheckApiResponse[]
  /** Undefined on a misconfigured deployment; the CTA is hidden rather than dead. */
  portalUrl: string | undefined
}

type HouseholdEnrollmentResult = 'allEnrolled' | 'noneEnrolled' | 'mixedEnrolled' | 'indeterminate'

function computeHouseholdEnrollmentResult(
  enrolledCount: number,
  notEnrolledCount: number
): HouseholdEnrollmentResult {
  if (enrolledCount > 0 && notEnrolledCount === 0) {
    return 'allEnrolled'
  } else if (notEnrolledCount > 0 && enrolledCount === 0) {
    return 'noneEnrolled'
  } else if (enrolledCount > 0 && notEnrolledCount > 0) {
    return 'mixedEnrolled'
  } else {
    return 'indeterminate'
  }
}

export function ResultsPage({ results, portalUrl }: ResultsPageProps) {
  const { t, i18n } = useTranslation('result')
  const { pageTitleText } = getStateConfig(getState())

  // This season's application. Null when the enable_apply flag is off or no
  // destination is configured, and the apply blocks degrade away with it.
  const applyHref = useApplyHref()

  // Next season's application, offered because this season's window has closed,
  // so enable_apply does not gate it — only a configured destination does. The
  // link and its wait note degrade away together while the closure line stays.
  // The mixed variant also drops its numbered next-steps list, since the portal
  // step is then the only actionable one.
  const nextSeasonApplyHref = getApplyHref(i18n.language)

  // A closed season answers in the past tense and carries no apply paths at all,
  // which is wider than applyHref going null — that only removes the destination.
  const { season } = useEnrollmentSeason()
  const isClosed = season === 'closed'

  // Closure copy plus the optional summer-2027 application link.
  const apply2027Block = () => (
    <>
      <p>{t('applyForSebtClosedBody2')}</p>
      {nextSeasonApplyHref && (
        <>
          <p>
            <a
              href={nextSeasonApplyHref}
              data-analytics-cta="apply_cta"
              data-testid="apply-2027-link"
            >
              {t('applyForSebtClosedBody3')}
            </a>
          </p>
          <RichText>{t('applyForSebtClosedBody4')}</RichText>
        </>
      )}
    </>
  )

  const portalNextStep = (
    <section data-testid="next-step-portal">
      <h2 className="usa-process-list__heading margin-top-4">
        {t('streamlinedEnrolledAlertTitle')}
      </h2>
      <div className="margin-top-2">
        <RichText>{t('streamlinedEnrolledAlertBody')}</RichText>
      </div>
      {portalUrl && (
        <p>
          <a
            href={portalUrl}
            className="usa-button"
            data-testid="portal-link"
          >
            {t('streamlinedEnrolledAction')}
          </a>
        </p>
      )}
    </section>
  )

  const apply2027NextStep = (
    <section data-testid="next-step-apply-2027">
      <h2 className="usa-process-list__heading margin-top-4">
        {t('applyForSebtClosedActionApply')}
      </h2>
      <p className="margin-top-05">{t('applyForSebtBody2')}</p>
      {apply2027Block()}
    </section>
  )

  const { distinguishNoResults, resultsLayout } = getFlowConfig()
  const summarizesHousehold = resultsLayout === 'household'

  const enrolled = results.filter((r) => mapApiStatus(r.status) === 'enrolled')
  const matchFailures = results.filter((r) => mapApiStatus(r.status) === 'notEnrolled')
  const unresolved = results.filter((r) => mapApiStatus(r.status) === 'error')

  // Where a state's backend cannot tell "no match at all" from "found but not
  // matched", both arrive here as the same real-world answer, so they get the
  // same treatment rather than a separate screen for an unreachable state.
  const notEnrolled = distinguishNoResults ? matchFailures : [...matchFailures, ...unresolved]
  const errors = distinguishNoResults ? unresolved : []

  const householdEnrollmentResult = computeHouseholdEnrollmentResult(
    enrolled.length,
    notEnrolled.length
  )

  // Closed-season copy sits under the same key with `Closed` after the outcome
  // prefix: streamlinedEnrolledTitle -> streamlinedEnrolledClosedTitle.
  const outcomePrefix = enrolled.length > 0 ? 'streamlinedEnrolled' : 'applyForSebt'
  const singleOutcomeKey = (suffix: string) =>
    `${outcomePrefix}${isClosed ? 'Closed' : ''}${suffix}`

  // Once the season closes, a not-enrolled check has nothing to say past its
  // heading: no application left to explain, and no eligibility left to screen for.
  const singleOutcomeHasBody = enrolled.length > 0 || !isClosed

  // A household summary covers several outcomes at once, so it keeps one
  // neutral heading and names each child below it. A single-outcome flow has
  // one answer to give, and that answer is the heading.
  const singleOutcomeTitleKey =
    isClosed && enrolled.length === 0 ? CLOSED_NOT_ENROLLED_TITLE_KEY : singleOutcomeKey('Title')
  const titleKey = summarizesHousehold ? 'title' : singleOutcomeTitleKey

  // The outcome-to-artwork mapping is state-specific, so it lives in the asset
  // manifest rather than in filenames chosen here.
  const isNotEnrolledOutcome = ['noneEnrolled', 'indeterminate'].includes(householdEnrollmentResult)
  const notEnrolledAsset = isClosed ? 'resultsNotEnrolledClosed' : 'resultsNotEnrolled'
  const icon = getCheckerAssetPath(isNotEnrolledOutcome ? notEnrolledAsset : 'resultsEnrolled')

  return (
    <div className="usa-section">
      <div className="grid-container">
        {icon && (
          <Image
            src={icon}
            alt=""
            width={100}
            height={75}
            aria-hidden="true"
          />
        )}
        <PageHeading className={`font-family-sans font-sans-xl ${pageTitleText} margin-top-1`}>
          {t(titleKey)}
        </PageHeading>

        {/* Only a household summary names the children it checked. */}
        {summarizesHousehold &&
          ['mixedEnrolled', 'allEnrolled'].includes(householdEnrollmentResult) && (
            <div className="usa-summary-box">
              <EnrolledSection results={enrolled} />
            </div>
          )}

        {summarizesHousehold && householdEnrollmentResult === 'mixedEnrolled' && (
          <section
            className="margin-top-3"
            data-testid="not-enrolled-inline"
          >
            <RichText>{t('applyForSebtClosedBody1')}</RichText>
            <ul>
              {notEnrolled.map((child) => (
                <ChildResultCard
                  key={child.checkId}
                  firstName={child.firstName}
                  lastName={child.lastName}
                  displayStatus="notEnrolled"
                />
              ))}
            </ul>
          </section>
        )}

        {summarizesHousehold && householdEnrollmentResult === 'noneEnrolled' && (
          <div className="usa-summary-box">
            <NotEnrolledSection results={notEnrolled} />
          </div>
        )}

        {summarizesHousehold && householdEnrollmentResult === 'indeterminate' && (
          <div
            className="usa-summary-box"
            data-testid="no-info-summary-box"
          >
            <section>
              <h4 className="usa-summary-box__heading">{t('noneBody1')}</h4>
              <div className="usa-summary-box__text">
                <ul>
                  {errors.map((child) => (
                    <ChildResultCard
                      key={child.checkId}
                      firstName={child.firstName}
                      lastName={child.lastName}
                      displayStatus="error"
                    />
                  ))}
                </ul>
              </div>
            </section>
          </div>
        )}

        {summarizesHousehold &&
          householdEnrollmentResult === 'mixedEnrolled' &&
          nextSeasonApplyHref && (
            <section data-testid="next-steps">
              <h2 className="font-family-sans margin-top-4">
                {t('streamlinedEnrolledStepsHeading')}
              </h2>
              <ol className="usa-process-list  margin-top-1">
                <li className="usa-process-list__item margin-top-2">{portalNextStep}</li>
                <li className="usa-process-list__item margin-top-2">{apply2027NextStep}</li>
              </ol>
            </section>
          )}

        {/* Without an application destination the 2027 step would be an
            instruction with nothing to act on, so the portal step stands alone
            (as on the all-enrolled page) and the not-enrolled children get the
            same explanation and closure line as the no-results page. */}
        {summarizesHousehold &&
          householdEnrollmentResult === 'mixedEnrolled' &&
          !nextSeasonApplyHref && (
            <>
              <section>{portalNextStep}</section>
              <section className="margin-top-3">
                <p>{t('applyForSebtBody2')}</p>
                {apply2027Block()}
              </section>
            </>
          )}

        {summarizesHousehold && householdEnrollmentResult === 'noneEnrolled' && (
          <section className="margin-top-3">{apply2027Block()}</section>
        )}

        {summarizesHousehold && householdEnrollmentResult === 'indeterminate' && (
          <section className="margin-top-3">
            <p>{t('applyForSebtBody2')}</p>
            {apply2027Block()}
          </section>
        )}

        {summarizesHousehold && householdEnrollmentResult === 'allEnrolled' && (
          <section>{portalNextStep}</section>
        )}

        {/* One answer for one child: the heading states the outcome and the
            body explains what it means. An enrolled student then gets the
            portal, which is where the benefit details live. */}
        {!summarizesHousehold && singleOutcomeHasBody && (
          <section className="margin-top-3">
            <div className="usa-prose">
              <RichText>{t(singleOutcomeKey('Body'))}</RichText>
            </div>

            {enrolled.length > 0 ? (
              <section data-testid="next-step-portal">
                {isClosed ? (
                  /* No alert once the season is over: an alert marks something to
                     act on, and this is a record of where benefits already went.
                     The portal pointer leads and the explanation follows it. */
                  <div className="usa-prose margin-top-4">
                    <p>
                      <a
                        href={portalUrl}
                        className="text-bold"
                        data-testid="portal-alert-link"
                      >
                        {t(singleOutcomeKey('AlertTitle'))}
                      </a>
                    </p>
                    <RichText>{t(singleOutcomeKey('AlertBody'))}</RichText>
                  </div>
                ) : (
                  /* USWDS alert classes rather than the shared Alert: this body is
                     several paragraphs, which cannot nest inside that component's
                     single <p>, and its role="alert" would make static page content
                     interrupt screen readers. */
                  <div className="usa-alert usa-alert--success margin-top-4">
                    <div className="usa-alert__body">
                      <h2 className="usa-alert__heading font-family-sans font-sans-md">
                        {t('streamlinedEnrolledAlertTitle')}
                      </h2>
                      <div className="usa-alert__text">
                        <RichText>{t('streamlinedEnrolledAlertBody')}</RichText>
                        <p>
                          <a
                            href={portalUrl}
                            className="text-bold"
                            data-testid="portal-alert-link"
                          >
                            {t('streamlinedEnrolledAlertAction')}
                          </a>
                        </p>
                      </div>
                    </div>
                  </div>
                )}
                <p>
                  <a
                    href={portalUrl}
                    className="usa-button"
                    data-testid="portal-link"
                  >
                    {t('streamlinedEnrolledAction')}
                  </a>
                </p>
              </section>
            ) : (
              <EligibilityAccordion applyHref={applyHref} />
            )}
          </section>
        )}

        {/* A single-outcome flow finishes one child at a time, so the results
            are where the next check begins. It sits above the deadline so the
            household is settled before the visitor leaves to apply. Both
            outcomes share one past-tense wording once the season has closed. */}
        {allowsSequentialChecks() && (
          <CheckAnotherChildCard
            copy={enrolled.length > 0 ? 'streamlinedEnrolledCard2' : 'applyForSebtCard2'}
            {...(isClosed && { bodyKey: CLOSED_CHECK_ANOTHER_BODY_KEY })}
          />
        )}

        {!summarizesHousehold && enrolled.length === 0 && !isClosed && (
          <ApplicationAvailable applyHref={applyHref} />
        )}
      </div>
    </div>
  )
}
