'use client'

import { getCheckerAssetPath } from '@/lib/checkerAssetPath'
import { Button } from '@sebt/design-system'
import { PageHeading } from '@sebt/design-system/src/components/ui/PageHeading'
import { getState, getStateConfig } from '@sebt/design-system/src/lib/state'
import Image from 'next/image'
import { useRouter } from 'next/navigation'
import { useTranslation } from 'react-i18next'
import { useEnrollment } from '../context/EnrollmentContext'
import { ChildReviewCard } from './ChildReviewCard'

interface ReviewPageProps {
  onSubmit: () => void
}

// This page carries no busy state of its own: while the enrollment check is in
// flight, the review/page.tsx container replaces it wholesale with the
// LoadingInterstitial, so button-level loading props here would never render.
export function ReviewPage({ onSubmit }: ReviewPageProps) {
  // confirmInfo title/body exist only in the CO sheet (DC marks them !N/A!);
  // a DC build renders raw key names on this screen.
  const { t } = useTranslation('confirmInfo')
  const { pageTitleText } = getStateConfig(getState())
  const { t: tCommon } = useTranslation('common')
  const { t: tLanding } = useTranslation('landing')
  const router = useRouter()
  const { state, setEditingChildId, removeChild } = useEnrollment()
  const reviewCard = getCheckerAssetPath('reviewCard')

  function handleEdit(id: string) {
    setEditingChildId(id)
    router.push('/check')
  }

  return (
    <div className="usa-section">
      <div className="grid-container">
        {reviewCard && (
          <Image
            src={reviewCard}
            alt=""
            width={100}
            height={75}
            aria-hidden="true"
          />
        )}
        <PageHeading className={`font-family-sans font-sans-xl margin-top-1 ${pageTitleText}`}>
          {t('title')}
        </PageHeading>
        <p className="usa-prose">{t('body')}</p>

        <div className="margin-top-3">
          {state.children.map((child) => (
            <ChildReviewCard
              key={child.id}
              child={child}
              onEdit={handleEdit}
              onRemove={removeChild}
            />
          ))}
        </div>

        <div className="margin-top-3">
          <button
            type="button"
            className="usa-link usa-button--unstyled display-flex flex-align-center"
            onClick={() => {
              setEditingChildId(null)
              router.push('/check')
            }}
          >
            <svg
              className="usa-icon margin-right-1"
              aria-hidden="true"
              focusable="false"
              role="img"
            >
              <use xlinkHref="/img/sprite.svg#add_circle" />
            </svg>
            {t('actionAdd')}
          </button>
        </div>
        <div className="display-flex flex-row flex-align-center margin-top-4">
          <Button
            variant="outline"
            className="margin-right-1"
            onClick={() => router.push('/check')}
          >
            {tCommon('back')}
          </Button>
          <Button
            onClick={onSubmit}
            disabled={state.children.length === 0}
          >
            {tLanding('closedAction')}
          </Button>
        </div>
      </div>
    </div>
  )
}
