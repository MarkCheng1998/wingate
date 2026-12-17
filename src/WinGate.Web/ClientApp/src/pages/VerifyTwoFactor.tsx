import { useState } from 'react';
import { useNavigate, useSearchParams } from 'react-router-dom';
import { api } from '../api/client';
import { Icon, SecurityIcon, KeyIcon } from '../components/Icons';
import ParticleField from '../components/ParticleField';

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
    } catch (err: any) {
      setError(err?.response?.data?.error || '验证失败，请检查验证码');
    } finally {
      setIsPending(false);
    }
  };

  return (
    <div className="auth-page">
      <section className="auth-visual">
        <ParticleField color="167, 139, 250" />
        <span className="fx-orb one" />
        <span className="fx-orb two" />
        <div className="auth-visual-inner">
          <div className="auth-logo">
            <span className="brand-mark"><SecurityIcon style={{ color: '#fff' }} /></span>
            <div>
              <div className="brand-name">WinGate</div>
              <div className="brand-sub">REMOTE WORKSPACE</div>
            </div>
          </div>
          <h1 className="auth-headline">
            多一层防护，<br />
            <em className="text-shimmer">多一份安心</em>
          </h1>
          <p className="auth-lead">
            双因子认证为你的账户增加额外的安全屏障。即使密码泄露，未经授权的访问也会被拦截。
          </p>
          <div className="auth-features">
            <div className="auth-feature">
              <span className="feature-icon"><KeyIcon /></span>
              支持 TOTP 认证器与邮箱验证码
            </div>
            <div className="auth-feature">
              <span className="feature-icon"><Icon name="shield" /></span>
              所有验证请求均加密传输
            </div>
          </div>
        </div>
      </section>

      <section className="auth-panel">
        <div className="auth-card">
          <div className="auth-card-title">双因子认证</div>
          <div className="auth-card-sub">
            {method === 'Email'
              ? '验证码已发送到您的邮箱，请输入邮件中的 6 位验证码完成登录'
              : '请输入认证器中的 6 位验证码以完成登录'}
          </div>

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
                <Icon name="alert" size={14} style={{ verticalAlign: '-2px', marginRight: 6 }} />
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
      </section>
    </div>
  );
}
