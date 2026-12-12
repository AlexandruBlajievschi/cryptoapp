import { createLazyFileRoute } from '@tanstack/react-router'
import { useQuery } from '@tanstack/react-query'
import { getMarketCoins } from '../api/getMarketCoins'

export const Route = createLazyFileRoute('/dashboard')({
  component: Dashboard,
})

function Dashboard() {
  const {
    data: coins,
    isPending,
    isError,
    isFetching,
    refetch,
  } = useQuery({
    queryKey: ['market', 'coins'],
    queryFn: ({ signal }) => getMarketCoins(signal),
    staleTime: 60_000,
    refetchOnWindowFocus: false,
    refetchOnReconnect: false,
    retry: false,
  })

  return (
    <>
      <h1>Welcome to the dashboard!</h1>
      {isPending && <p role="status">Loading market coins...</p>}
      {isError && (
        <div>
          <p role="alert">
            {coins
              ? 'Could not refresh market coins. Showing previously loaded data.'
              : 'Market data is currently unavailable. Please try again.'}
          </p>
          <button
            type="button"
            onClick={() => void refetch()}
            disabled={isFetching}
          >
            Try again
          </button>
        </div>
      )}
      {isFetching && !isPending && (
        <p role="status">Updating market coins...</p>
      )}
      {coins?.length === 0 && <p>No market coins are available yet.</p>}
      {coins && coins.length > 0 && (
        <>
          <p>Loaded {coins.length} coins.</p>
          <ul>
            {coins.map((coin) => (
              <li key={coin.id}>
                {coin.name} ({coin.symbol})
              </li>
            ))}
          </ul>
        </>
      )}
    </>
  )
}
