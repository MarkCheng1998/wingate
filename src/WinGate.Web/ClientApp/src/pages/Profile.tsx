import { useState, useEffect } from 'react';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import QRCode from 'qrcode';
import { api } from '../api/client';
import { useToast } from '../hooks/useToast';
import { useCurrentUser } from '../hooks/useCurrentUser';
import { Icon, CheckIcon, LockIcon, SecurityIcon, MailIcon, ProfileIcon } from '../components/Icons';

export default function Profile() {
  const queryClient = useQueryClient();
  const [currentPassword, setCurrentPassword] = useState('');
  const [newPassword, setNewPassword] = useState('');
  const [confirmPassword, setConfirmPassword] = useState('');
  const { message, isError, showMsg } = useToast();

  const [show2fa, setShow2fa] = useState(false);
  const [twoFaMethod, setTwoFaMethod] = useState<'Totp' | 'Email'>('Totp');
  const [totpSecret, setTotpSecret] = useState('');
  const [totpUri, setTotpUri] = useState('');
  const [qrDataUrl, setQrDataUrl] = useState('');
  const [twoFaCode, setTwoFaCode] = useState('');

  // otpAuth URI 变化时生成二维码，供认证器 App 扫码导入
  useEffect(() => {
    if (!totpUri) { setQrDataUrl(''); return; }
    let cancelled = false;
    QRCode.toDataURL(totpUri, { margin: 1, width: 200, color: { dark: '#0b1020', light: '#ffffff' } })
      .then(url => { if (!cancelled) setQrDataUrl(url); })
      .catch(() => { if (!cancelled) setQrDataUrl(''); });
    return () => { cancelled = true; };
  }, [totpUri]);
  const [disableCode, setDisableCode] = useState('');
  const [showDisable, setShowDisable] = useState(false);

  const { user } = useCurrentUser();

  const changePasswordMutation = useMutation({
    mutationFn: (data: { currentPassword: string; newPassword: string }) =>
      api.post('/auth/change-password', data),
    onSuccess: () => {
      setCurrentPassword('');
      setNewPassword('');
      setConfirmPassword('');
      showMsg('密码已修改成功', false);
      queryClient.invalidateQueries();
    },
    onError: (err: any) => showMsg(err?.response?.data?.error || '修改失败', true),
  });

  const handleSubmit = () => {
    if (!currentPassword) return showMsg('请输入当前密码', true);
    if (!newPassword || newPassword.length < 8) return showMsg('新密码长度至少 8 位', true);
    if (newPassword !== confirmPassword) return showMsg('两次输入的新密码不一致', true);
    changePasswordMutation.mutate({ currentPassword, newPassword });
  };

  const setupMutation = useMutation({
    mutationFn: () => api.get('/auth/2fa/setup'),
    onSuccess: res => {
      setTotpSecret(res.data.secretKey);
      setTotpUri(res.data.otpAuthUri);
    },
    onError: () => showMsg('获取设置信息失败', true),
  });

  const enableEmailMutation = useMutation({
    mutationFn: (code: string) => api.post('/auth/2fa/enable', { method: 'Email', code }),
    onSuccess: () => { showMsg('Email 双因子认证已启用', false); setShow2fa(false); },
    onError: (err: any) => showMsg(err?.response?.data?.error || '启用失败', true),
  });

  const setupTotpMutation = useMutation({
    mutationFn: (code: string) => api.post('/auth/2fa/setup-totp', { method: 'Totp', code }),
    onSuccess: () => {
      showMsg('TOTP 双因子认证已启用', false);
      setShow2fa(false);
      setTotpSecret('');
      setTotpUri('');
    },
    onError: (err: any) => showMsg(err?.response?.data?.error || '验证失败', true),
  });

  const sendEmailMutation = useMutation({
    mutationFn: () => api.post('/auth/2fa/send-email'),
    onSuccess: () => showMsg('验证码已发送到您的邮箱', false),
    onError: () => showMsg('发送失败', true),
  });

  const disableMutation = useMutation({
    mutationFn: (code: string) => api.post('/auth/2fa/disable', { code }),
    onSuccess: () => { showMsg('双因子认证已禁用', false); setShowDisable(false); setDisableCode(''); },
    onError: (err: any) => showMsg(err?.response?.data?.error || '禁用失败', true),
  });

  return (
    <div className="page">
      <div className="page-header">
        <div>
          <h1 className="page-title">个人设置</h1>
          <p className="page-subtitle">管理账户信息与双因子认证</p>
        </div>
      </div>

      {message && (
        <div className={`toast${isError ? ' error' : ''}`} role="status">
          <Icon name={isError ? 'alert' : 'check'} />
          {message}
        </div>
      )}

      <div style={{ display: 'grid', gap: 20, maxWidth: 640 }}>
        {/* 账户信息 */}
        <section className="card card-pad">
            <h2 style={{ fontSize: 16, fontWeight: 600, color: 'var(--text-primary)', marginBottom: 18, display: 'flex', alignItems: 'center', gap: 9 }}>
            <ProfileIcon style={{ color: 'var(--primary)' }} />
            账户信息
          </h2>
          <div style={{ display: 'grid', gap: 12 }}>
            <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center' }}>
              <span className="label">用户名</span>
              <span className="cell-strong">{user.username || '—'}</span>
            </div>
            <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center' }}>
              <span className="label">角色</span>
              <span className={`badge ${user.role === 'Admin' ? 'badge-purple' : 'badge-success'}`}>
                {user.role || 'User'}
              </span>
            </div>
          </div>
        </section>

        {/* 双因子认证 */}
        <section className="card card-pad">
            <h2 style={{ fontSize: 16, fontWeight: 600, color: 'var(--text-primary)', marginBottom: 6, display: 'flex', alignItems: 'center', gap: 9 }}>
            <SecurityIcon style={{ color: 'var(--purple)' }} />
            双因子认证
          </h2>
          <p className="page-subtitle" style={{ marginBottom: 18 }}>为账户增加额外的安全保护层</p>

          {!show2fa && !showDisable ? (
            <div className="actions" style={{ flexWrap: 'wrap' }}>
              <button
                className="btn btn-primary"
                onClick={() => { setShow2fa(true); setTwoFaMethod('Totp'); setupMutation.mutate(); }}
              >
                <Icon name="key" />
                启用 TOTP 认证
              </button>
              <button
                className="btn btn-ghost"
                onClick={() => { setShow2fa(true); setTwoFaMethod('Email'); sendEmailMutation.mutate(); }}
              >
                <MailIcon />
                启用 Email 认证
              </button>
              <button className="btn btn-danger" onClick={() => setShowDisable(true)}>
                禁用 2FA
              </button>
            </div>
          ) : showDisable ? (
            <div className="form-stack">
              <p className="label">请输入验证码以禁用双因子认证</p>
              <div className="actions">
                <input
                  className="input"
                  style={{ width: 200, textAlign: 'center', letterSpacing: 4 }}
                  value={disableCode}
                  onChange={e => setDisableCode(e.target.value.replace(/\D/g, '').slice(0, 6))}
                  placeholder="000000"
                />
                <button className="btn btn-danger" onClick={() => disableMutation.mutate(disableCode)}
                  disabled={disableMutation.isPending || disableCode.length !== 6}>
                  确认禁用
                </button>
                <button className="btn btn-ghost" onClick={() => setShowDisable(false)}>取消</button>
              </div>
            </div>
          ) : twoFaMethod === 'Totp' ? (
            <div className="form-stack">
              {totpSecret && (
                <div className="totp-setup">
                  {qrDataUrl ? (
                    <div className="totp-qr">
                      <img src={qrDataUrl} alt="TOTP 二维码" width={180} height={180} />
                      <span className="cell-muted" style={{ fontSize: 11 }}>用认证器 App 扫码</span>
                    </div>
                  ) : (
                    <div className="totp-qr totp-qr-loading"><span className="spinner" />二维码生成中</div>
                  )}
                  <div className="totp-secret">
                    <p className="label" style={{ marginBottom: 8 }}>或手动输入密钥</p>
                    <code className="code-chip" style={{ display: 'block', padding: 10, color: 'var(--warning)', wordBreak: 'break-all' }}>
                      {totpSecret}
                    </code>
                    <p className="cell-muted" style={{ fontSize: 12, marginTop: 6 }}>
                      密钥仅显示一次，请妥善保存；泄露后请立即重置。
                    </p>
                  </div>
                </div>
              )}
              <p className="label">请输入认证器生成的 6 位验证码确认</p>
              <div className="actions">
                <input
                  className="input code-input"
                  style={{ width: 200, padding: 10, letterSpacing: 4, fontSize: 16 }}
                  value={twoFaCode}
                  onChange={e => setTwoFaCode(e.target.value.replace(/\D/g, '').slice(0, 6))}
                  placeholder="000000"
                />
                <button className="btn btn-success" onClick={() => setupTotpMutation.mutate(twoFaCode)}
                  disabled={setupTotpMutation.isPending || twoFaCode.length !== 6}>
                  确认启用
                </button>
                <button className="btn btn-ghost" onClick={() => { setShow2fa(false); setTotpSecret(''); setTotpUri(''); }}>
                  取消
                </button>
              </div>
            </div>
          ) : (
            <div className="form-stack">
              <p className="label">已发送验证码到您的邮箱，请输入 6 位验证码确认启用</p>
              <div className="actions">
                <input
                  className="input"
                  style={{ width: 200, textAlign: 'center', letterSpacing: 4 }}
                  value={twoFaCode}
                  onChange={e => setTwoFaCode(e.target.value.replace(/\D/g, '').slice(0, 6))}
                  placeholder="000000"
                />
                <button className="btn btn-success" onClick={() => enableEmailMutation.mutate(twoFaCode)}
                  disabled={enableEmailMutation.isPending || twoFaCode.length !== 6}>
                  确认启用
                </button>
                <button className="btn btn-ghost" onClick={() => { setShow2fa(false); setTotpSecret(''); }}>
                  取消
                </button>
              </div>
            </div>
          )}
        </section>

        {/* 修改密码 */}
        <section className="card card-pad">
            <h2 style={{ fontSize: 16, fontWeight: 600, color: 'var(--text-primary)', marginBottom: 18, display: 'flex', alignItems: 'center', gap: 9 }}>
            <LockIcon style={{ color: 'var(--warning)' }} />
            修改密码
          </h2>
          <div className="form-stack" style={{ maxWidth: 380 }}>
            <div className="field">
              <label className="label">当前密码</label>
              <input className="input" type="password" value={currentPassword}
                onChange={e => setCurrentPassword(e.target.value)} placeholder="输入当前密码" />
            </div>
            <div className="field">
              <label className="label">新密码</label>
              <input className="input" type="password" value={newPassword}
                onChange={e => setNewPassword(e.target.value)} placeholder="至少 8 位" />
            </div>
            <div className="field">
              <label className="label">确认新密码</label>
              <input className="input" type="password" value={confirmPassword}
                onChange={e => setConfirmPassword(e.target.value)} placeholder="再次输入新密码" />
            </div>
            <p className="cell-muted" style={{ fontSize: 12 }}>密码要求：至少 8 位，包含大小写字母与数字。</p>
            <button className="btn btn-primary" onClick={handleSubmit}
              disabled={changePasswordMutation.isPending} style={{ alignSelf: 'flex-start' }}>
              {changePasswordMutation.isPending ? <span className="spinner" /> : <CheckIcon />}
              {changePasswordMutation.isPending ? '修改中...' : '修改密码'}
            </button>
          </div>
        </section>
      </div>
    </div>
  );
}
