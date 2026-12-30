import { useLayoutEffect, useRef, useState } from 'react'
import { Alert, Button, Loader } from '@mantine/core'
import { IconDownload } from '@tabler/icons-react'
import { useQueryClient } from '@tanstack/react-query'
import { getCurrentUser } from '../../api/auth'
import { exportTransactions } from '../../api/portfolio'
import { HttpError } from '../../lib/http'
import { recheckDeniedPlan, useEntitlements } from '../../lib/useEntitlements'
import { recheckSession } from '../../lib/useSession'

function saveCsv(file: Blob) {
  const link = document.createElement('a')
  link.download = 'portfolio-transactions.csv'
  link.href = URL.createObjectURL(file)
  try {
    link.click()
  } finally {
    window.setTimeout(() => URL.revokeObjectURL(link.href), 0)
  }
}

export function ExportTransactions({ userId }: { userId: string }) {
  const { entitlements, planCacheKey, retry, isError } = useEntitlements()
  const client = useQueryClient()
  const request = useRef<AbortController | null>(null)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')

  // Keep the request through same-account refreshes, but cancel on downgrade or logout.
  useLayoutEffect(() => {
    return () => {
      request.current?.abort()
      request.current = null
    }
  }, [userId, planCacheKey])

  async function download() {
    if (!entitlements?.isPremium || request.current) return
    const controller = new AbortController()
    request.current = controller
    const { signal } = controller
    setBusy(true)
    setError('')
    try {
      const file = await exportTransactions(signal)
      signal.throwIfAborted()
      // Another tab may have replaced the session cookie during the export.
      const owner = await getCurrentUser(signal)
      signal.throwIfAborted()
      if (owner?.id !== userId) throw new HttpError(401)
      saveCsv(file)
    } catch (failure) {
      if (signal.aborted) return
      if (failure instanceof HttpError && failure.status === 401) {
        setError('Your session changed. Sign in again to export.')
        await recheckSession(client)
      } else if (failure instanceof HttpError && failure.status === 403) {
        setError('CSV export requires an active Premium subscription.')
        await recheckDeniedPlan(client, userId)
      } else {
        setError(
          failure instanceof Error && failure.name === 'TimeoutError'
            ? 'The export timed out. Please try again.'
            : 'Could not download your transactions. Check your connection and try again.',
        )
      }
    } finally {
      if (request.current === controller) request.current = null
      if (!request.current) setBusy(false)
    }
  }

  return (
    <>
      {(entitlements?.isPremium || busy) && (
        <Button
          variant="light"
          leftSection={
            busy ? <Loader size={16} /> : <IconDownload size={16} aria-hidden />
          }
          disabled={busy}
          aria-busy={busy}
          onClick={download}
        >
          {busy ? 'Exporting…' : error ? 'Try again' : 'Export CSV'}
        </Button>
      )}
      {error && (
        <Alert color="red" w="100%">
          {error}
          {isError && (
            <Button variant="light" onClick={() => void retry()}>
              Recheck plan
            </Button>
          )}
        </Alert>
      )}
    </>
  )
}
