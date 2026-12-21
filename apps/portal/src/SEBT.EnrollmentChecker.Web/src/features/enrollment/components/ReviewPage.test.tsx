import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { useEffect } from 'react'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { EnrollmentProvider, useEnrollment } from '../context/EnrollmentContext'
import { ReviewPage } from './ReviewPage'

const mockPush = vi.fn()
vi.mock('next/navigation', () => ({ useRouter: () => ({ push: mockPush }) }))

// Helper to pre-populate context with a child
function ReviewPageWithChild({ onSubmit }: { onSubmit: () => void }) {
  return (
    <EnrollmentProvider>
      <Seeder />
      <ReviewPage onSubmit={onSubmit} />
    </EnrollmentProvider>
  )
}
function Seeder() {
  const { addChild } = useEnrollment()
  // useEffect with empty deps so the seed fires exactly once per mount —
  // calling addChild during render would re-fire on every parent re-render and
  // pile up duplicate children.
  useEffect(() => {
    addChild({ firstName: 'Jane', lastName: 'Doe', month: '4', day: '12', year: '2015' })
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [])
  return null
}

describe('ReviewPage', () => {
  // EnrollmentProvider persists state to sessionStorage; without clearing,
  // earlier tests' seeded children bleed into later tests and we see duplicates.
  beforeEach(() => {
    sessionStorage.clear()
    mockPush.mockClear()
  })

  it('lists added children', async () => {
    render(<ReviewPageWithChild onSubmit={vi.fn()} />)
    expect(await screen.findByText(/Jane Doe/i)).toBeInTheDocument()
  })

  it('calls onSubmit when Check enrollment is clicked', async () => {
    const onSubmit = vi.fn()
    render(<ReviewPageWithChild onSubmit={onSubmit} />)
    await screen.findByText(/Jane Doe/i)
    await userEvent.click(screen.getByRole('button', { name: 'Check enrollment' }))
    expect(onSubmit).toHaveBeenCalled()
  })

  it('places Add another child before Back and Check enrollment', async () => {
    render(<ReviewPageWithChild onSubmit={vi.fn()} />)
    await screen.findByText(/Jane Doe/i)
    const names = screen
      .getAllByRole('button')
      .map((button) => button.textContent)
      .filter((name) => ['Add another child', 'Back', 'Check enrollment'].includes(name ?? ''))
    expect(names).toEqual(['Add another child', 'Back', 'Check enrollment'])
  })

  it('shows a decorative plus icon on Add another child', async () => {
    render(<ReviewPageWithChild onSubmit={vi.fn()} />)
    await screen.findByText(/Jane Doe/i)
    const addAnother = screen.getByRole('button', { name: 'Add another child' })
    const icon = addAnother.querySelector('svg')
    expect(icon).toHaveAttribute('aria-hidden', 'true')
    expect(icon?.querySelector('use')?.getAttribute('xlink:href')).toBe('/img/sprite.svg#add_circle')
  })

  it('navigates to /check when Add Another is clicked', async () => {
    render(<ReviewPageWithChild onSubmit={vi.fn()} />)
    await screen.findByText(/Jane Doe/i)
    await userEvent.click(screen.getByRole('button', { name: /add another child/i }))
    expect(mockPush).toHaveBeenCalledWith('/check')
  })

  it('removes a child from the review list when Remove is clicked', async () => {
    render(<ReviewPageWithChild onSubmit={vi.fn()} />)
    await screen.findByText(/Jane Doe/i)
    await userEvent.click(screen.getByRole('button', { name: /remove/i }))
    expect(screen.queryByText(/Jane Doe/i)).not.toBeInTheDocument()
  })

  it('disables Check enrollment when the last child is removed and ignores clicks', async () => {
    const onSubmit = vi.fn()
    render(<ReviewPageWithChild onSubmit={onSubmit} />)
    await screen.findByText(/Jane Doe/i)
    await userEvent.click(screen.getByRole('button', { name: /remove/i }))
    const submit = screen.getByRole('button', { name: 'Check enrollment' })
    expect(submit).toBeDisabled()
    await userEvent.click(submit)
    expect(onSubmit).not.toHaveBeenCalled()
  })
})
