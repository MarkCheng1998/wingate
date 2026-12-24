import { useEffect, useState } from 'react';
import { useNavigate, useLocation } from 'react-router-dom';
import { api } from '../api/client';
import { AppsIcon, CloseIcon, ChevronLeftIcon } from '../components/Icons';
import { useGuacSession } from '../hooks/useGuacSession';
import { PrintNotificationCenter } from '../components/PrintDialog';

interface AppConnInfo {
  /** 不透明的启动凭据 id：connect-app 用它换回服务端暂存的凭据 */
  launchId: string;
  connectionId: string;
  /** 服务端建档的会话 id，断开时回写结束状态 */
  sessionId?: string;
  wsUrl: string;
  appName: string;
  displayName: string;
  hostname: string;
  port: number;
}

interface ConnectAppResponse {
  wsUrl: string;
  ticket?: string;
  connectionId: string;
  sessionId?: string;
  parameters: Record<string, unknown>;
}

// StrictMode 下 effect 会 setup→cleanup→setup 执行两次；launchId 是服务端一次性凭据，
// 必须复用同一个 in-flight 请求，否则第二次请求会因凭据已被消费而失败。
const connectAppRequests = new Map<string, Promise<ConnectAppResponse>>();

function requestConnectApp(launchId: string): Promise<ConnectAppResponse> {
  const existing = connectAppRequests.get(launchId);
  if (existing) return existing;
  const request = api
    .post<ConnectAppResponse>('/guac/connect-app', { launchId, width: 1280, height: 720 })
    .then(r => r.data);
  connectAppRequests.set(launchId, request);
  request.finally(() => connectAppRequests.delete(launchId)).catch(() => undefined);
  return request;
}

export default function RemoteApp() {
  const location = useLocation();
  const navigate = useNavigate();
  const [connected, setConnected] = useState(false);
  const [error, setError] = useState('');
  const [statusText, setStatusText] = useState('正在连接...');
  const [sessionId, setSessionId] = useState<string | undefined>(undefined);
  const appInfo = location.state as AppConnInfo | null;

  const { displayRef, start, stop } = useGuacSession();

  useEffect(() => {
    if (!appInfo) return;
    let cancelled = false;

    const connect = async () => {
      try {
        // Only send the opaque launchId — no credentials ever touch the browser.
        // The server exchanges it for the parked username/password/program.
        const launchId = appInfo.launchId || appInfo.connectionId;
        const data = await requestConnectApp(launchId);
        if (cancelled) return;

        const activeSessionId = data.sessionId ?? appInfo.sessionId;
        setSessionId(activeSessionId);
        setConnected(true);
        start({
          wsUrl: data.wsUrl,
          ticket: data.ticket,
          connectionId: data.connectionId,
          sessionId: activeSessionId,
          parameters: data.parameters,
          onStatus: setStatusText,
          onError: message => { setError(message); setConnected(false); },
          onDisconnected: () => {
            if (activeSessionId) api.delete(`/sessions/${activeSessionId}`).catch(() => undefined);
            setConnected(false);
          },
        });
      } catch (err: any) {
        if (!cancelled) setError(err?.response?.data?.error || '连接失败');
      }
    };
    connect();
    return () => { cancelled = true; };
    // appInfo 来自 location.state，生命周期内不变
  }, [appInfo, start]);

  const handleDisconnect = () => {
    if (sessionId) {
      api.delete(`/sessions/${sessionId}`).catch(() => undefined);
    }
    stop();
    navigate('/apps');
  };

  if (!appInfo) {
    return (
      <div className="page" style={{ display: 'flex', alignItems: 'center', justifyContent: 'center' }}>
        <div className="card card-pad" style={{ textAlign: 'center', maxWidth: 440, width: '100%' }}>
          <div className="empty-icon" style={{ marginBottom: 16 }}><AppsIcon /></div>
          <h2 style={{ color: '#fff', fontSize: 18, marginBottom: 8 }}>未找到应用连接信息</h2>
          <p className="page-subtitle" style={{ marginBottom: 20 }}>请从应用管理页面启动应用</p>
          <button className="btn btn-primary" onClick={() => navigate('/apps')}>
            <ChevronLeftIcon />
            返回应用管理
          </button>
        </div>
      </div>
    );
  }

  if (connected) {
    return (
      <div style={{ display: 'flex', flexDirection: 'column', height: 'calc(100vh - 64px)', margin: -28, minHeight: 480 }}>
        <div className="session-bar">
          <div className="actions">
            <span className="badge badge-success"><span className="status-dot pulse" />已连接</span>
            <span className="cell-strong">{appInfo.displayName}</span>
            <span className="cell-muted" style={{ fontSize: 12 }}>{appInfo.hostname}:{appInfo.port}</span>
          </div>
          <div className="actions">
            <span className="cell-muted" style={{ fontSize: 12 }}>{statusText}</span>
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
      <div className="card" style={{ padding: 36, width: '100%', maxWidth: 420, textAlign: 'center' }}>
        <div className="empty-icon" style={{ marginBottom: 20 }}><AppsIcon /></div>
        <h2 style={{ color: '#fff', fontSize: 20, marginBottom: 8 }}>{appInfo.displayName}</h2>
        <p className="page-subtitle" style={{ marginBottom: 20 }}>
          正在启动应用 · 目标服务器 {appInfo.hostname}
        </p>
        {error ? (
          <div className="auth-error" role="alert" style={{ marginBottom: 20 }}>{error}</div>
        ) : (
          <div className="loading" style={{ padding: 12 }}>
            <span className="spinner" />
            <span>{statusText}</span>
          </div>
        )}
        {error && (
          <button className="btn btn-primary" onClick={() => navigate('/apps')}>
            <ChevronLeftIcon />
            返回应用管理
          </button>
        )}
      </div>
    </div>
  );
}
