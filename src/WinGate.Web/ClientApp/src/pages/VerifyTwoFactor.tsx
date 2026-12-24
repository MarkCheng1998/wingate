import { useState } from 'react';
import { useNavigate, useSearchParams } from 'react-router-dom';
import { api } from '../api/client';
import { Icon } from '../components/Icons';

export default function VerifyTwoFactor() {
  const [searchParams] = useSearchParams();
  const navigate = useNavigate();
  const userId = searchParams.get('userId') || '';
  const method = searchParams.get('method') || 'Totp';
  const [code, setCode] = useState('');
  const [error, setError] = useState('');
  const [isPending, setIsPending] = useState(false);

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setError('');
    if (code.length !== 6) {
      setError('请输入 6 位验证码');
      return;
    }
    if (!userId) {
      setError('验证会话已失效，请重新登录');
      return;
    }
    setIsPending(true);
    try {
      const res = await api.post('/auth/verify-2fa', { userId, code });
      localStorage.setItem('token', res.data.token);
      localStorage.setItem(
        'user',
        JSON.stringify({ username: res.data.username, role: res.data.role })
      );
      navigate('/dashboard', { replace: true });
    } catch (err: unknown) {
      const data = (err as { response?: { data?: { error?: string } } })?.response?.data;
      setError(data?.error || '验证失败，请检查验证码');
    } finally {
      setIsPending(false);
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

          <h1 className="auth-card-title">双因子验证</h1>
          <p className="auth-card-sub">
            {method === 'Email'
              ? '验证码已发送到您的邮箱，请输入邮件中的 6 位验证码'
              : '请输入认证器 App 中显示的 6 位验证码'}
          </p>

          <form className="auth-form" onSubmit={handleSubmit}>
            <div className="field">
              <label className="label" htmlFor="code">验证码</label>
              <input
                id="code"
                className="input code-input"
                type="text"
                inputMode="numeric"
                autoComplete="one-time-code"
                value={code}
                onChange={e => setCode(e.target.value.replace(/\D/g, '').slice(0, 6))}
                placeholder="000000"
                maxLength={6}
                autoFocus
                required
              />
            </div>

            {error && (
              <div className="auth-error" role="alert">
                <Icon name="alert" size={14} />
                {error}
              </div>
            )}

            <button className="btn btn-primary auth-submit" type="submit" disabled={isPending}>
              {isPending ? <span className="spinner" /> : <Icon name="check" />}
              {isPending ? '验证中...' : '验证并登录'}
            </button>
            <button
              type="button"
              className="btn btn-ghost auth-submit"
              onClick={() => navigate('/login')}
            >
              返回登录
            </button>
          </form>
        </div>
      </div>
    </div>
  );
}
