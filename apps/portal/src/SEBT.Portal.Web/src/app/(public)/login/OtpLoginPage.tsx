'use client'

import { LoginForm } from '@/features/auth'
import { PageHeading, type StateCode, TextLink, getStateLinks } from '@sebt/design-system'
import { useTranslation } from 'react-i18next'

export function OtpLoginPage({ state }: { state: StateCode }) {
  const { t } = useTranslation('login')
  const links = getStateLinks(state)

  return (
    <div className="usa-section">
      <div className="grid-container maxw-tablet">
        <section aria-labelledby="login-title">
          <PageHeading
            id="login-title"
            className="font-sans-xl text-bold line-height-sans-1 margin-bottom-3"
          >
            {t('otpTitle')}
          </PageHeading>

          <p className="margin-top-4 font-sans-sm">{t('otpBody')}</p>
          <LoginForm />

          <p className="margin-top-4 font-sans-sm">
            <TextLink
              href={links.external.contactUsAssistance}
              target="_blank"
              rel="noopener noreferrer"
            >
              {t('logInDisclaimerBody2')}
            </TextLink>
          </p>
        </section>
      </div>
    </div>
  )
}
