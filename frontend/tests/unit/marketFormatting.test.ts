// @vitest-environment node
import { describe, expect, it } from 'vitest'
import {
  formatFullPercentChange,
  formatMarketCapUsd,
  formatPercentChange,
  formatPriceUsd,
  formatUtcTimestamp,
  oldestQuoteTimestamp,
} from '../../src/lib/marketFormat'
import { bitcoin, ethereum } from '../support/coins'

describe('Prices and market caps', () => {
  it('shows ordinary USD prices with two decimal places', () => {
    expect(formatPriceUsd(60000.5)).toBe('$60,000.50')
  })
  it('keeps enough decimal places for a small coin price', () => {
    expect(formatPriceUsd(0.00001234)).toBe('$0.00001234')
  })
  it('does not present a tiny positive price as zero', () => {
    expect(formatPriceUsd(0.000000001)).toBe('<$0.00000001')
  })
  it('shows a real zero price as zero', () => {
    expect(formatPriceUsd(0)).toBe('$0.00')
  })
  it('labels an invalid price unavailable', () => {
    expect(formatPriceUsd(NaN)).toBe('Unavailable')
  })
  it('shows market caps in whole dollars', () => {
    expect(formatMarketCapUsd(1234567.8)).toBe('$1,234,568')
  })
  it('labels an infinite market cap unavailable', () => {
    expect(formatMarketCapUsd(Infinity)).toBe('Unavailable')
  })
})

describe('Percentage changes', () => {
  it('adds a plus sign to a rising price', () => {
    expect(formatFullPercentChange(2)).toBe('+2.00%')
  })
  it('preserves the minus sign for a falling price', () => {
    expect(formatFullPercentChange(-6.12)).toBe('-6.12%')
  })
  it('shows no direction sign for zero change', () => {
    expect(formatFullPercentChange(0)).toBe('0.00%')
  })
  it('shortens a large badge value while retaining the full value separately', () => {
    expect(formatPercentChange(1500)).toBe('+1.5k%')
    expect(formatFullPercentChange(1500)).toBe('+1,500.00%')
  })
  it('labels an invalid change unavailable', () => {
    expect(formatPercentChange(NaN)).toBe('Unavailable')
  })
})

describe('Quote freshness', () => {
  it('displays provider timestamps in UTC', () => {
    expect(formatUtcTimestamp(Date.parse('2026-12-12T12:00:00+02:00'))).toBe(
      '12 Dec 2026, 10:00 UTC',
    )
  })
  it('labels an invalid timestamp unavailable', () => {
    expect(formatUtcTimestamp(NaN)).toBe('Unavailable')
  })
  it('chooses the oldest quote even when coins are not in time order', () => {
    // Arrange
    const olderEthereum = {
      ...ethereum,
      lastUpdatedUtc: '2026-12-12T09:00:00Z',
    }
    // Act
    const oldest = oldestQuoteTimestamp([bitcoin, olderEthereum])
    // Assert
    expect(oldest).toBe(Date.parse('2026-12-12T09:00:00Z'))
  })
  it('does not claim a freshness time when a quote date is invalid', () => {
    expect(
      oldestQuoteTimestamp([
        bitcoin,
        { ...ethereum, lastUpdatedUtc: 'invalid' },
      ]),
    ).toBeNull()
  })
  it('has no oldest quote for an empty market', () => {
    expect(oldestQuoteTimestamp([])).toBeNull()
  })
})
