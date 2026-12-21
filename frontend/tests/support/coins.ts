import type { MarketCoin, MarketSentiment } from '../../src/types/market'

export const bitcoin: MarketCoin = {
  id: 1,
  name: 'Bitcoin',
  symbol: 'BTC',
  rank: 1,
  priceUsd: 60000.5,
  marketCapUsd: 1200000000000,
  volume24hUsd: 53000000000,
  change24hPercent: 2,
  lastUpdatedUtc: '2026-12-12T10:00:00Z',
}
export const ethereum: MarketCoin = {
  ...bitcoin,
  id: 1027,
  name: 'Ethereum',
  symbol: 'ETH',
  rank: 2,
  priceUsd: 3000,
  marketCapUsd: 300000000000,
  change24hPercent: -1,
}
// Deliberately use an ID different from its rank to catch navigation mistakes.
export const litecoin: MarketCoin = {
  ...bitcoin,
  id: 2,
  name: 'Litecoin',
  symbol: 'LTC',
  rank: 12,
  priceUsd: 90,
  marketCapUsd: 6000000000,
  change24hPercent: 0,
}
export const marketCoins = [litecoin, bitcoin, ethereum]

export const marketSentiment: MarketSentiment = {
  isAvailable: true,
  score: 14,
  classification: 'Extreme Fear',
  timestamp: '2026-12-21T00:00:00Z',
}

export const unavailableSentiment = {
  isAvailable: false,
  score: null,
  classification: null,
  timestamp: null,
}
