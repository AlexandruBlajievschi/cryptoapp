import { createLazyFileRoute } from '@tanstack/react-router'

export const Route = createLazyFileRoute('/')({
  component: Home,
})

function Home() {
  return (
    <>
      <h1>Welcome to the Crypto Guide application</h1>
      <p>This page will help you dive deeper into the crypto world!</p>
    </>
  )
}
