import { createRootRoute } from '@tanstack/react-router'
import App from '../App'

export const Route = createRootRoute({
  component: App,
  notFoundComponent: NotFound,
})

function NotFound() {
  return (
    <div>
      <h1>404 - Page Not Found</h1>
      <p>Sorry, the page you are looking for doesn't exist</p>
    </div>
  )
}
