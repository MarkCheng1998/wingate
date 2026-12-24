import { useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { useQuery } from '@tanstack/react-query';
import { api } from '../api/client';
import { qk } from '../api/queryKeys';
import { DesktopIcon, PrinterIcon, ChevronLeftIcon, CloseIcon, ActivityIcon } from '../components/Icons';
import { useGuacSession, downloadPrintJob } from '../hooks/useGuacSession';
import { PrintNotificationCenter } from '../components/PrintDialog';

interface ConnInfo {
  connectionId: string;
  sessionId?: string;
  wsUrl: string;
  ticket?: string;
  protocol: string;
  parameters: Record<string, unknown>;
}

interface ServerOption {
  id: string;
  hostname: string;
  ipAddress: string;
  port: number;
  status: string;
}

export default function RemoteDesktop() {
  // 目标服务器必须来自服务端列表：连接地址由后端按 serverId 下发，
  // 浏览器无法再指定任意 RDP 主机。
  const [selectedServerId, setSelectedServerId] = useState('');
  const { data: servers, isLoading: serversLoading } = useQuery({
    queryKey: qk.servers,
    queryFn: () => api.get<ServerOption[]>('/servers').then(r => r.data),
    staleTime: 15_000,
  });
  const availableServers = (servers ?? []).filter(s => s.status === 'Online');

  const [username, setUsername] = useState('');
  const [password, setPassword] = useState('');
  const [connected, setConnected] = useState(false);
  const [connInfo, setConnInfo] = useState<ConnInfo | null>(null);
  const [error, setError] = useState('');
  const [statusText, setStatusText] = useState('');
  const [pending, setPending] = useState(false);
  const navigate = useNavigate();

  const { displayRef, start, stop, clientRef } = useGuacSession();

  // 断开时回写会话状态，避免仪表盘会话列表永远停留在 Active。
  // 归属校验由后端负责，失败静默忽略（断连不应阻塞用户）。
  const endServerSession = (info: ConnInfo | null) => {
    if (!info?.sessionId) return;
    api.delete(`/sessions/${info.sessionId}`).catch(() => undefined);
  };

  const handleConnect = async () => {
    if (!selectedServerId) {
      setError('请选择目标服务器');
      return;
    }
    setError('');
    setPending(true);
    setStatusText('正在建立连接...');
    try {
      const res = await api.post<ConnInfo>('/guac/connect', {
        serverId: selectedServerId, username, password, width: 1280, height: 720,
      });

      setConnInfo(res.data);
      setConnected(true);
      start({
        wsUrl: res.data.wsUrl,
        ticket: res.data.ticket,
        connectionId: res.data.connectionId,
        sessionId: res.data.sessionId,
        parameters: res.data.parameters,
        onStatus: setStatusText,
        onError: message => { setError(message); setConnected(false); },
        onDisconnected: () => { endServerSession(res.data); setConnected(false); },
        onPrint: downloadPrintJob,
      });
    } catch (err: any) {
      setError(err?.response?.data?.error || '连接失败，请检查凭据或服务器状态');
    } finally {
      setPending(false);
    }
  };

  const handleDisconnect = () => {
    endServerSession(connInfo);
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
        <PrintNotificationCenter />
      </div>
    );
  }

  return (
    <div className="page" style={{ display: 'flex', alignItems: 'center', justifyContent: 'center', minHeight: 'calc(100vh - 64px)' }}>
      <div className="card" style={{ padding: 32, width: '100%', maxWidth: 440 }}>
        <div className="empty-icon" style={{ marginBottom: 20, width: 52, height: 52 }}><DesktopIcon /></div>
        <h1 className="auth-card-title" style={{ fontSize: 22 }}>远程桌面连接</h1>
        <p className="auth-card-sub">从已发布服务器中选择目标，输入凭据建立 RDP 会话</p>

        <div className="form-stack">
          <div className="field">
            <label className="label">目标服务器</label>
            <select
              className="input"
              value={selectedServerId}
              onChange={e => setSelectedServerId(e.target.value)}
              disabled={serversLoading}
            >
              <option value="">{serversLoading ? '加载中...' : '请选择服务器'}</option>
              {availableServers.map(s => (
                <option key={s.id} value={s.id}>
                  {s.hostname}（{s.ipAddress}:{s.port}）
                </option>
              ))}
            </select>
          </div>
          {!serversLoading && availableServers.length === 0 && (
            <div className="auth-error" role="alert">暂无在线服务器，请联系管理员</div>
          )}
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

          <button className="btn btn-primary" style={{ width: '100%' }} onClick={handleConnect} disabled={pending || !selectedServerId}>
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
