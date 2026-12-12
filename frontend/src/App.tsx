import './App.css'
import { Link, Outlet } from '@tanstack/react-router'

function App() {
  return (
    <>
      <a className="skip-link" href="#main-content">
        Skip to content
      </a>
      <header className="site-header">
        <div className="app-container">
          <p className="site-name">CryptoGuide</p>
          <nav className="site-nav" aria-label="Main navigation">
            <ul>
              <li>
                <Link to="/" activeOptions={{ exact: true }}>
                  Home
                </Link>
              </li>
              <li>
                <Link to="/account">Account</Link>
              </li>
              <li>
                <Link to="/dashboard">Dashboard</Link>
              </li>
              <li>
                <Link to="/learn">Learn</Link>
              </li>
              <li>
                <Link to="/portfolio">Portfolio</Link>
              </li>
              <li>
                <Link to="/premium">Premium</Link>
              </li>
              <li>
                <Link to="/watchlist">Watchlist</Link>
              </li>
            </ul>
          </nav>
        </div>
      </header>
      <main
        id="main-content"
        className="app-container page-content"
        tabIndex={-1}
      >
        <Outlet />
      </main>
    </>
  )
}

export default App
