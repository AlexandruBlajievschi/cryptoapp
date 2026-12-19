export interface Account {
  id: string
  email: string | null
}

export interface Credentials {
  email: string
  password: string
}

export interface LoginCredentials extends Credentials {
  rememberMe: boolean
}

export interface Antiforgery {
  headerName: string
  requestToken: string
}
