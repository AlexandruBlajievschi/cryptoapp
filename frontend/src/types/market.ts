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
