import { Button } from './Button'
import type { AlertProps, AlertVariant } from './types'

const variantClasses: Record<AlertVariant, string> = {
  info: 'usa-alert--info',
  success: 'usa-alert--success',
  warning: 'usa-alert--warning',
  error: 'usa-alert--error',
  emergency: 'usa-alert--emergency'
}

export function Alert({
  variant = 'info',
  heading,
  headingClassName = '',
  textClassName = '',
  children,
  slim = false,
  noIcon = false,
  className = '',
  announce = true,
  onDismiss,
  dismissLabel
}: AlertProps) {
  const baseClass = 'usa-alert'
  // eslint-disable-next-line security/detect-object-injection -- variant is typed AlertVariant
  const variantClass = variantClasses[variant]
  const slimClass = slim ? 'usa-alert--slim' : ''
  const noIconClass = noIcon ? 'usa-alert--no-icon' : ''
  const dismissibleClass = onDismiss ? 'usa-alert--dismissible' : ''
  const combinedClassName =
    `${baseClass} ${variantClass} ${slimClass} ${noIconClass} ${dismissibleClass} ${className}`.trim()

  return (
    <div
      className={combinedClassName}
      role={announce ? 'alert' : undefined}
    >
      <div className="usa-alert__body">
        {heading && <h4 className={`usa-alert__heading ${headingClassName}`.trim()}>{heading}</h4>}
        <p className={`usa-alert__text ${textClassName}`.trim()}>{children}</p>
      </div>
      {onDismiss && (
        <Button
          variant="unstyled"
          className="usa-alert__close"
          aria-label={dismissLabel}
          onClick={onDismiss}
        >
          {/* USWDS's `close`, inlined because this package ships no assets
              and the checker deploys under a basePath. */}
          <svg
            className="usa-icon"
            viewBox="0 0 24 24"
            aria-hidden="true"
            focusable="false"
          >
            <path d="M19 6.41 17.59 5 12 10.59 6.41 5 5 6.41 10.59 12 5 17.59 6.41 19 12 13.41 17.59 19 19 17.59 13.41 12z" />
          </svg>
        </Button>
      )}
    </div>
  )
}
