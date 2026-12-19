import {
  Container,
  createTheme,
  mergeThemeOverrides,
  Skeleton,
} from '@mantine/core'

export const theme = createTheme({
  respectReducedMotion: true,
  fontFamily:
    'system-ui, -apple-system, BlinkMacSystemFont, "Segoe UI", sans-serif',
  lineHeights: { md: '1.5' },
  components: {
    Container: Container.extend({
      defaultProps: { size: '72rem', px: 'clamp(1rem, 4vw, 2rem)' },
    }),
  },
})

export const reducedMotionTheme = mergeThemeOverrides(theme, {
  components: {
    Skeleton: Skeleton.extend({ defaultProps: { animate: false } }),
  },
})

export const shellColors = {
  text: '#172033',
  header: '#f4f7fb',
  border: '#d5deeb',
  activeText: '#173c83',
}
