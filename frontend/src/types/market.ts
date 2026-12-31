export interface MarketResult<T> {
  data: T
  isStale: boolean
}

export interface MarketCoin {
  id: number
  name: string
  symbol: string
  rank: number
  priceUsd: number
  marketCapUsd: number
  volume24hUsd: number
  change24hPercent: number
  lastUpdatedUtc: string
}

export interface MarketCoinsResponse {
  data: MarketCoin[]
}

export interface MarketSentiment {
  isAvailable: true
  score: number
  classification: string
  timestamp: string
}
