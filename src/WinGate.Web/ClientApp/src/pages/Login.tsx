import { useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { authApi } from '../api/auth';
import { Icon, LockIcon } from '../components/Icons';

interface LoginResult {
  token?: string;
  expiresAt?: string;
  username?: string;
  role?: string;
  error?: string;
  message?: string;
  pendingUserId?: string;
  method?: string;
}

export default function Login() {
  const [username, setUsername] = useState('');
  const [password, setPassword] = useState('');
  const [error, setError] = useState('');
  const [pending, setPending] = useState(false);
  const navigate = useNavigate();

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setError('');
    setPending(true);
    try {
      const res = (await authApi.login({ username, password })) as unknown as LoginResult;
      if (res.error === 'TwoFactorRequired' && res.pendingUserId) {
        navigate(`/verify-2fa?userId=${res.pendingUserId}&method=${res.method || 'Totp'}`);
        return;
      }
      if (!res.token || !res.username || !res.role) {
        setError(res.message || res.error || '登录失败，请检查用户名和密码');
        return;
      }
      localStorage.setItem('token', res.token);
      localStorage.setItem(
        'user',
        JSON.stringify({ username: res.username, role: res.role })
      );
      navigate('/dashboard', { replace: true });
    } catch (err: unknown) {
      const data = (err as { response?: { data?: LoginResult } })?.response?.data;
      if (data?.error === 'TwoFactorRequired' && data.pendingUserId) {
        navigate(`/verify-2fa?userId=${data.pendingUserId}&method=${data.method || 'Totp'}`);
        return;
      }
      setError(data?.message || data?.error || '登录失败，请检查用户名和密码');
    } finally {
      setPending(false);
    }
  };

  return (
    <div className="auth-page">
      <div className="auth-panel">
        <div className="auth-card">
          <div className="auth-brand">
            <span className="brand-mark">
              <svg viewBox="0 0 24 24" fill="none" stroke="#fff" strokeWidth="2.2" strokeLinecap="round" strokeLinejoin="round">
                <path d="M3 7.5 12 3l9 4.5-9 4.5-9-4.5Z" />
                <path d="M3 12l9 4.5 9-4.5" />
                <path d="M3 16.5 12 21l9-4.5" />
              </svg>
            </span>
            <div>
              <div className="brand-name">WinGate</div>
              <div className="brand-sub">管理控制台</div>
            </div>
          </div>

          <h1 className="auth-card-title">登录</h1>
          <p className="auth-card-sub">使用管理员分配的账号访问系统</p>

          <form className="auth-form" onSubmit={handleSubmit}>
            <div className="field">
              <label className="label" htmlFor="login-username">用户名</label>
              <input
                id="login-username"
                className="input"
                type="text"
                value={username}
                onChange={e => setUsername(e.target.value)}
                placeholder="请输入用户名"
                autoComplete="username"
                required
              />
            </div>
            <div className="field">
              <label className="label" htmlFor="login-password">密码</label>
              <input
                id="login-password"
                className="input"
                type="password"
                value={password}
                onChange={e => setPassword(e.target.value)}
                placeholder="请输入密码"
                autoComplete="current-password"
                required
              />
            </div>

            {error && (
              <div className="auth-error" role="alert">
                <Icon name="alert" size={14} />
                {error}
              </div>
            )}

            <button className="btn btn-primary auth-submit" type="submit" disabled={pending}>
              {pending ? <span className="spinner" /> : <LockIcon />}
              {pending ? '正在登录...' : '登录'}
            </button>
          </form>

          <div className="auth-alt">登录遇到问题请联系系统管理员</div>
        </div>
      </div>
    </div>
  );
}
