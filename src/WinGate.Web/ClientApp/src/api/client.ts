import axios from 'axios';

// In dev, Vite proxy forwards /api -> backend. In production, same origin.
const API_BASE = '/api';

export const api = axios.create({
  baseURL: API_BASE,
  headers: { 'Content-Type': 'application/json' }
});

api.interceptors.request.use(config => {
  const token = localStorage.getItem('token');
  if (token) {
    config.headers.Authorization = `Bearer ${token}`;
  }
  return config;
});

api.interceptors.response.use(
  response => response,
  error => {
    const url: string = error.config?.url ?? '';
    const isCredentialEndpoint =
      url.startsWith('/auth/login') ||
      url.startsWith('/auth/verify-2fa') ||
      url.startsWith('/auth/register');
    const onAuthPage =
      window.location.pathname === '/login' ||
      window.location.pathname === '/verify-2fa';

    // 登录/2FA 校验失败的 401 要交给页面展示错误，不能整页跳转刷新。
    if (error.response?.status === 401 && !isCredentialEndpoint && !onAuthPage) {
      localStorage.removeItem('token');
      localStorage.removeItem('user');
      window.location.href = '/login';
    }
    return Promise.reject(error);
  }
);
