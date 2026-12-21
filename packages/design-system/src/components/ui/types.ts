import type { ButtonHTMLAttributes, InputHTMLAttributes, ReactNode } from 'react'

export type ButtonVariant = 'primary' | 'secondary' | 'outline' | 'unstyled'

export interface ButtonProps extends ButtonHTMLAttributes<HTMLButtonElement> {
  variant?: ButtonVariant
  fullWidth?: boolean
  isLoading?: boolean
  /**
   * @deprecated The processing state keeps the button label unchanged; render a
   * ProcessingIndicator beside the button instead of swapping the label.
   */
  loadingText?: string
}

export type AlertVariant = 'info' | 'success' | 'warning' | 'error' | 'emergency'

interface AlertBaseProps {
  variant?: AlertVariant
  heading?: string
  headingClassName?: string
  textClassName?: string
  children: ReactNode
  slim?: boolean
  noIcon?: boolean
  className?: string
  /** False drops `role="alert"`, so screen readers read it in page order instead of announcing it. */
  announce?: boolean
}

/** A close button needs both its handler and its accessible name, so they come as a pair. */
type AlertDismissProps =
  | { onDismiss: () => void; dismissLabel: string }
  | { onDismiss?: never; dismissLabel?: never }

export type AlertProps = AlertBaseProps & AlertDismissProps

export type DetailsHeadingLevel = 2 | 3 | 4

export interface DetailsProps {
  /** Trigger text. Becomes the button's accessible name, so pass translated copy. */
  summary: string
  children: ReactNode
  /** Optional icon rendered before the summary, e.g. a USWDS sprite `<svg>`. */
  icon?: ReactNode
  /** Heading level wrapping the trigger. Pick the one that fits the page outline. */
  headingLevel?: DetailsHeadingLevel
  defaultExpanded?: boolean
  className?: string
}

export interface InputFieldProps extends Omit<InputHTMLAttributes<HTMLInputElement>, 'id'> {
  label: string
  error?: string
  hint?: string
  isRequired?: boolean
}
