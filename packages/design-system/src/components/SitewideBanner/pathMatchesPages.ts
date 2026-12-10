function normalizePath(path: string): string {
  const withLeadingSlash = `/${path.trim().replace(/^\/+/, '')}`
  return withLeadingSlash.replace(/\/+$/, '') || '/'
}

/**
 * True when the banner applies to `pathname`: no pages means every page, otherwise the pathname
 * must equal a listed path exactly (case-sensitive) after normalizing slashes.
 */
export function pathMatchesPages(pathname: string, pages: string[] | undefined): boolean {
  if (!pages?.length) {
    return true
  }
  return pages.some((page) => normalizePath(page) === normalizePath(pathname))
}
