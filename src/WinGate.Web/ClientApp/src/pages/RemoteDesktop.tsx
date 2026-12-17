import { useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { api } from '../api/client';
import { DesktopIcon, PrinterIcon, ChevronLeftIcon, CloseIcon, ActivityIcon } from '../components/Icons';
import { useGuacSession, downloadPrintJob } from '../hooks/useGuacSession';

interface ConnInfo {
  connectionId: string;
  wsUrl: string;
  ticket?: string;
  protocol: string;
  parameters: Record<string, unknown>;
}

export default function RemoteDesktop() {
  const [hostname, setHostname] = useState('');
  const [username, setUsername] = useState('');
  const [password, setPassword] = useState('');
  const [connected, setConnected] = useState(false);
  const [connInfo, setConnInfo] = useState<ConnInfo | null>(null);
  const [error, setError] = useState('');
  const [statusText, setStatusText] = useState('');
  const [pending, setPending] = useState(false);
  const navigate = useNavigate();

  const { displayRef, start, stop, clientRef } = useGuacSession();

  const handleConnect = async () => {
    if (!hostname.trim()) {
      setError('请输入主机地址');
      return;
    }
    setError('');
    setPending(true);
    setStatusText('正在建立连接...');
    try {
      const res = await api.post<ConnInfo>('/guac/connect', {
        hostname: hostname.trim(), username, password, port: 3389, width: 1280, height: 720,
      });

      setConnInfo(res.data);
      setConnected(true);
      start({
        wsUrl: res.data.wsUrl,
        ticket: res.data.ticket,
        parameters: res.data.parameters,
        onStatus: setStatusText,
        onError: message => { setError(message); setConnected(false); },
        onDisconnected: () => setConnected(false),
        onPrint: downloadPrintJob,
      });
    } catch (err: any) {
      setError(err?.response?.data?.error || '连接失败，请检查服务器地址和凭据');
    } finally {
      setPending(false);
    }
  };

  const handleDisconnect = () => {
    stop();
    setConnected(false);
    setConnInfo(null);
  };

  if (connected && connInfo) {
    return (
      <div style={{ display: 'flex', flexDirection: 'column', height: 'calc(100vh - 64px)', margin: -28, minHeight: 480 }}>
        <div className="session-bar">
          <div className="actions">
            <span className="badge badge-success"><span className="status-dot pulse" />已连接</span>
            <span className="cell-strong">
              {String(connInfo.parameters.hostname)}:{String(connInfo.parameters.port)}
            </span>
            <span className="code-chip">{String(connInfo.connectionId).slice(0, 8)}</span>
          </div>
          <div className="actions">
            <button className="icon-btn" title="远程打印"
              onClick={() => clientRef.current?.sendKeyEvent(1, 0xFFE9)}>
              <PrinterIcon />
            </button>
            <span className="cell-muted" style={{ fontSize: 12 }}>{statusText}</span>
            <span className="badge badge-info">{connInfo.protocol.toUpperCase()}</span>
            <button className="btn btn-danger btn-sm" onClick={handleDisconnect}>
              <CloseIcon />
              断开
            </button>
          </div>
        </div>
        <div ref={displayRef} className="session-stage" />
      </div>
    );
  }

  return (
    <div className="page" style={{ display: 'flex', alignItems: 'center', justifyContent: 'center', minHeight: 'calc(100vh - 64px)' }}>
      <div className="card" style={{ padding: 32, width: '100%', maxWidth: 440 }}>
        <div className="empty-icon" style={{ marginBottom: 20, width: 52, height: 52 }}><DesktopIcon /></div>
        <h1 className="auth-card-title" style={{ fontSize: 22 }}>远程桌面连接</h1>
        <p className="auth-card-sub">输入目标主机与凭据以建立 RDP 会话</p>

        <div className="form-stack">
          <div className="field">
            <label className="label">主机地址（IP 或域名）</label>
            <input className="input" type="text" value={hostname}
              onChange={e => setHostname(e.target.value)} placeholder="例如: 192.168.1.100" />
          </div>
          <div className="form-grid">
            <div className="field">
              <label className="label">用户名</label>
              <input className="input" type="text" value={username}
                onChange={e => setUsername(e.target.value)} placeholder="用户名" />
            </div>
            <div className="field">
              <label className="label">密码</label>
              <input className="input" type="password" value={password}
                onChange={e => setPassword(e.target.value)} placeholder="密码" />
            </div>
          </div>

          {error && <div className="auth-error" role="alert">{error}</div>}
          {statusText && !error && (
            <div className="toast" style={{ marginBottom: 0, background: 'var(--info-soft)', color: 'var(--info)', borderColor: 'rgba(99,179,237,0.25)' }}>
              <ActivityIcon />
              {statusText}
            </div>
          )}

          <button className="btn btn-primary" style={{ width: '100%' }} onClick={handleConnect} disabled={pending}>
            {pending ? <span className="spinner" /> : <DesktopIcon />}
            {pending ? '连接中...' : '连接远程桌面'}
          </button>
          <button className="btn btn-ghost" style={{ width: '100%' }} onClick={() => navigate('/dashboard')}>
            <ChevronLeftIcon />
            返回仪表盘
          </button>
        </div>
      </div>
    </div>
  );
}
