import { Container, createTheme } from '@mantine/core'

export const theme = createTheme({
  fontFamily:
    'system-ui, -apple-system, BlinkMacSystemFont, "Segoe UI", sans-serif',
  lineHeights: { md: '1.5' },
  components: {
    Container: Container.extend({
      defaultProps: { size: '72rem', px: 'clamp(1rem, 4vw, 2rem)' },
    }),
  },
})

export const shellColors = {
  text: '#172033',
  header: '#f4f7fb',
  border: '#d5deeb',
  activeBackground: '#dbeafe',
  activeText: '#173c83',
}
