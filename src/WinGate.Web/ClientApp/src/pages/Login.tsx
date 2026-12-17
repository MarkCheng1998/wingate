import { useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { authApi } from '../api/auth';
import {
  Icon,
  DesktopIcon,
  SecurityIcon,
  ActivityIcon,
  LockIcon,
} from '../components/Icons';
import ParticleField from '../components/ParticleField';

function Brand() {
  return (
    <div className="auth-logo">
      <span className="brand-mark">
        <svg viewBox="0 0 24 24" fill="none" stroke="#fff" strokeWidth="2.2" strokeLinecap="round" strokeLinejoin="round">
          <path d="M3 7.5 12 3l9 4.5-9 4.5-9-4.5Z" />
          <path d="M3 12l9 4.5 9-4.5" />
          <path d="M3 16.5 12 21l9-4.5" />
        </svg>
      </span>
      <div>
        <div className="brand-name">WinGate</div>
        <div className="brand-sub">REMOTE WORKSPACE</div>
      </div>
    </div>
  );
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
      const res = await authApi.login({ username, password } as any);
      // TwoFactorRequired: 服务端可能返回 200 + error 字段
      if ('error' in res && res.error === 'TwoFactorRequired') {
        navigate(`/verify-2fa?userId=${(res as any).pendingUserId}&method=${(res as any).method || 'Totp'}`);
        return;
      }
      localStorage.setItem('token', res.token);
      localStorage.setItem(
        'user',
        JSON.stringify({ username: res.username, role: res.role })
      );
      navigate('/dashboard', { replace: true });
    } catch (err: any) {
      const data = err?.response?.data;
      if (data?.error === 'TwoFactorRequired' && data?.pendingUserId) {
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
      <section className="auth-visual">
        <ParticleField />
        <span className="fx-orb one" />
        <span className="fx-orb two" />
        <div className="auth-visual-inner">
          <Brand />
          <h1 className="auth-headline">
            随时随地，<br />
            <em className="text-shimmer">安全接入你的工作台</em>
          </h1>
          <p className="auth-lead">
            WinGate 提供企业级的远程桌面与应用发布能力。一个浏览器，即可连接你的 Windows 工作环境，无需复杂配置。
          </p>
          <div className="auth-features">
            <div className="auth-feature">
              <span className="feature-icon"><DesktopIcon /></span>
              HTML5 远程桌面，即开即用
            </div>
            <div className="auth-feature">
              <span className="feature-icon"><SecurityIcon /></span>
              JWT 鉴权与双因子认证保护
            </div>
            <div className="auth-feature">
              <span className="feature-icon"><ActivityIcon /></span>
              实时会话监控与操作审计
            </div>
          </div>
        </div>
      </section>

      <section className="auth-panel">
        <div className="auth-card">
          <div className="auth-card-title">欢迎回来</div>
          <div className="auth-card-sub">登录你的账户以继续访问控制台</div>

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
                <Icon name="alert" size={14} style={{ verticalAlign: '-2px', marginRight: 6 }} />
                {error}
              </div>
            )}

            <button className="btn btn-primary auth-submit" type="submit" disabled={pending}>
              {pending ? <span className="spinner" /> : <LockIcon />}
              {pending ? '正在登录...' : '登录'}
            </button>
          </form>

          <div className="auth-alt">WinGate · 安全的远程工作空间</div>
        </div>
      </section>
    </div>
  );
}
