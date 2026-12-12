// @sebt/design-system — public API
//
// This barrel is intentionally split: server-safe exports live here,
// while client-only exports that depend on react-i18next live in ./client.
// Mixing them in a single barrel causes react-i18next's module-level
// createContext() to be evaluated in the RSC layer (where it doesn't exist).

// UI primitive types (defined in types.ts, not in the component files themselves)
export type { ButtonProps, ButtonVariant, AlertProps, AlertVariant, DetailsProps, DetailsHeadingLevel, InputFieldProps } from './components/ui/types'

// Layout component types
export type { StateProps, HeaderProps, FooterProps, HelpSectionProps, LanguageSelectorProps } from './components/layout/types'

// Provider types
export type { I18nProviderProps } from './providers/types'

// UI primitives
export { Button } from './components/ui/Button'
export { InputField } from './components/ui/InputField'
export { Alert } from './components/ui/Alert'
export { Details } from './components/ui/Details'
export { TextLink } from './components/ui/TextLink'
// TextLinkProps is defined in TextLink.tsx itself (not in ui/types.ts)
export type { TextLinkProps } from './components/ui/TextLink'
export { SummaryBox } from './components/ui/SummaryBox'
export type { SummaryBoxProps } from './components/ui/SummaryBox'
export { PageFocusProvider } from './components/ui/PageFocusProvider'
export { PageHeading } from './components/ui/PageHeading'
export type { PageHeadingProps } from './components/ui/PageHeading'
export { RequiredFieldsNote } from './components/ui/RequiredFieldsNote'
export type { RequiredFieldsNoteProps } from './components/ui/RequiredFieldsNote'
export { LoadingInterstitial } from './components/ui/LoadingInterstitial'
export type { LoadingInterstitialProps } from './components/ui/LoadingInterstitial'
export { Spinner } from './components/ui/Spinner'
export type { SpinnerProps } from './components/ui/Spinner'
export { ProcessingFieldset } from './components/ui/ProcessingFieldset'
export type { ProcessingFieldsetProps } from './components/ui/ProcessingFieldset'
export { ProcessingIndicator } from './components/ui/ProcessingIndicator'
export type { ProcessingIndicatorProps } from './components/ui/ProcessingIndicator'

// Rich text rendering (markdown-to-jsx)
export { RichText } from './components/RichText/RichText'
export type { RichTextProps } from './components/RichText/RichText'

// Outage redirect choreography. Headless: each app resolves outage state its own way and
// passes the answer in. Safe for the main barrel — it uses next/navigation, not react-i18next.
export { OutageGuard, OUTAGE_PATH } from './components/OutageGuard/OutageGuard'
export type { OutageGuardProps } from './components/OutageGuard/OutageGuard'
export { createOutageFlagCache } from './lib/outageFlagCache'
export type { OutageFlagCache } from './lib/outageFlagCache'

// Sitewide banner state. The component itself lives in ./client because it depends on react-i18next.
export type { SitewideBannerState, SitewideBannerType } from './components/SitewideBanner/types'

// Layout chrome (server-safe — no react-i18next dependency)
export { SkipNav } from './components/layout/SkipNav'

// State configuration
export type { LoginMode, StateCode, StateConfig } from './lib/state'
export {
  STATE_CODES,
  getState,
  getStateConfig,
  getStateName,
  getSiteDisplayName,
  getPortalMetadataDescription,
  getStateAssetPath
} from './lib/state'

export { formatPersonName } from './lib/names'

// External links
export type { StateLinks, LinkItem } from './lib/links'
export { getStateLinks, getFooterLinks, getHelpLinks } from './lib/links'

// i18n types only (no runtime dependency on react-i18next)
export type { StateResources, SupportedLanguage } from './lib/i18n'
