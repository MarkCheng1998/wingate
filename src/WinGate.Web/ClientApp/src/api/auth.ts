import { api } from './client';

interface LoginRequest {
  username: string;
  password: string;
}

interface AuthResponse {
  token: string;
  expiresAt: string;
  username: string;
  role: string;
}

export const authApi = {
  login: (data: LoginRequest) =>
    api.post<AuthResponse>('/auth/login', data).then(r => r.data),

  register: (data: LoginRequest & { email: string }) =>
    api.post<AuthResponse>('/auth/register', data).then(r => r.data)
};
