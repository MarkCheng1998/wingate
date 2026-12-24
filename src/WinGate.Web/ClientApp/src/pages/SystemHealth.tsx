import { useQuery } from '@tanstack/react-query';
import { api } from '../api/client';
import { qk } from '../api/queryKeys';
import { ActivityIcon } from '../components/Icons';

interface HealthResponse {
  web: string;
  gateway: string;
  guacd: string;
  host?: {
    isWindows: boolean;
    osCaption: string;
    osVersion: string;
    osBuild: string;
    isWindowsServer: boolean;
    rdpWrapInstalled: boolean;
    singleSessionPerUser: boolean | null;
    multiSessionReady: boolean;
    recommendation: string;
  };
  timestamp: string;
}

function StatusCard({ label, value, hint }: { label: string; value: string; hint: string }) {
  const healthy = value === 'healthy';
  return (
    <div className="card card-pad">
      <div className="stat-label">{label}</div>
      <div style={{ margin: '12px 0' }}>
        <span className={`badge ${healthy ? 'badge-success' : 'badge-danger'}`}>
          <span className="status-dot" />
          {value}
        </span>
      </div>
      <div className="cell-muted" style={{ fontSize: 12 }}>{hint}</div>
    </div>
  );
}

export default function SystemHealth() {
  const { data, isLoading, isError, refetch, isFetching } = useQuery({
    queryKey: qk.health,
    queryFn: () => api.get<HealthResponse>('/health').then(r => r.data),
    refetchInterval: 30_000,
  });

  return (
    <div className="page">
      <div className="page-header">
        <div>
          <h1 className="page-title">系统健康</h1>
          <p className="page-subtitle">Web / Gateway / guacd 跨进程依赖状态 · 每 30 秒刷新</p>
        </div>
        <button className="btn btn-ghost" onClick={() => refetch()} disabled={isFetching}>
          <ActivityIcon />
          {isFetching ? '刷新中...' : '立即刷新'}
        </button>
      </div>

      {isLoading && <div className="loading"><span className="spinner" /> 正在探测...</div>}
      {isError && (
        <div className="auth-error" role="alert">健康状态获取失败，请确认以管理员身份登录</div>
      )}
      {data && (
        <>
          <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(220px, 1fr))', gap: 16 }}>
            <StatusCard label="Web API" value={data.web} hint="当前 Web 进程" />
            <StatusCard label="Gateway" value={data.gateway} hint="WebSocket 隧道（端口以配置为准）" />
            <StatusCard label="guacd" value={data.guacd} hint="RDP 协议代理（端口以配置为准）" />
          </div>
          {data.host && (
            <section className="card card-pad" style={{ marginTop: 16 }}>
              <div className="section-title">主机多会话能力</div>
              <div style={{ display: 'flex', alignItems: 'center', gap: 12, flexWrap: 'wrap', marginTop: 12 }}>
                <span className={`badge ${!data.host.isWindows ? '' : data.host.multiSessionReady ? 'badge-success' : 'badge-warning'}`}>
                  <span className="status-dot" />
                  {!data.host.isWindows
                    ? '不适用'
                    : data.host.multiSessionReady
                      ? '支持多用户并发会话'
                      : '仅单会话'}
                </span>
                {data.host.isWindows && (
                  <span className="cell-muted" style={{ fontSize: 12 }}>
                    {data.host.osCaption} · Build {data.host.osBuild} · {data.host.isWindowsServer ? 'Windows Server' : 'Windows 客户端'}
                    {data.host.isWindowsServer ? '' : data.host.rdpWrapInstalled ? ' · RDP Wrapper 已安装' : ' · 未检测到 RDP Wrapper'}
                  </span>
                )}
              </div>
              {data.host.recommendation && (
                <p className="page-subtitle" style={{ marginTop: 10 }}>{data.host.recommendation}</p>
              )}
            </section>
          )}
          <div className="cell-muted" style={{ marginTop: 16, fontSize: 12 }}>
            探测时间：{new Date(data.timestamp).toLocaleString('zh-CN')}
          </div>
        </>
      )}
    </div>
  );
}
