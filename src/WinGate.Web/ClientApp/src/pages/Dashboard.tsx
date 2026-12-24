import { useState } from 'react';
import { useQuery, useMutation, useQueryClient } from '@tanstack/react-query';
import { useNavigate } from 'react-router-dom';
import { api } from '../api/client';
import { qk } from '../api/queryKeys';
import { useToast, apiError } from '../hooks/useToast';
import {
  Icon,
  type IconName,
  PlusIcon,
  DesktopIcon,
} from '../components/Icons';
import AnimatedNumber from '../components/AnimatedNumber';
import Sparkline from '../components/Sparkline';
import { useConfirm } from '../components/ConfirmDialog';
import { useCurrentUser } from '../hooks/useCurrentUser';

interface Session {
  id: string;
  rdsSessionId: number;
  state: string;
  clientIp: string;
  connectedAt: string;
}

type Stat = {
  label: string;
  value: number;
  suffix?: string;
  icon: IconName;
  color: string;
  tint: string;
  trend: number[];
};

function stateTone(state: string): string {
  if (state === 'Active') return 'badge-success';
  if (state === 'Disconnected') return 'badge-warning';
  return 'badge-danger';
}

/**
 * 用真实时间戳生成最近 7 个时间桶的累计曲线。
 * 替代原先硬编码的假趋势；无时序来源的指标用当前值平线，避免误导。
 */
function cumulativeTrend(timestamps: string[], buckets = 7, spanMs = 7 * 60_000): number[] {
  const now = Date.now();
  const step = spanMs / buckets;
  return Array.from({ length: buckets }, (_, i) => {
    const boundary = now - spanMs + (i + 1) * step;
    return timestamps.reduce((n, ts) => {
      const t = new Date(ts).getTime();
      return Number.isFinite(t) && t <= boundary ? n + 1 : n;
    }, 0);
  });
}

const flatTrend = (value: number, buckets = 7) => Array(buckets).fill(value) as number[];

export default function Dashboard() {
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const { message, isError, showMsg } = useToast();
  const { confirm, dialog } = useConfirm();
  const { isAdmin } = useCurrentUser();
  const [showHistory, setShowHistory] = useState(false);

  // 管理员看全局会话，普通用户只看自己的会话
  const { data: sessions, isLoading: sessionsLoading } = useQuery({
    queryKey: isAdmin ? qk.allSessions : qk.sessions,
    queryFn: () => api.get<Session[]>(isAdmin ? '/sessions/all' : '/sessions').then(r => r.data),
    refetchInterval: 10000,
  });

  // P0-2：管理员可切换查看已结束的历史会话，活跃列表不再堆积历史记录。
  const { data: history, isLoading: historyLoading } = useQuery({
    queryKey: qk.sessionHistory,
    queryFn: () => api.get<Session[]>('/sessions/history').then(r => r.data),
    enabled: isAdmin && showHistory,
  });

  const { data: servers } = useQuery({
    queryKey: qk.servers,
    queryFn: () => api.get<any[]>('/servers').then(r => r.data),
    refetchInterval: 30000,
  });

  const { data: apps } = useQuery({
    queryKey: qk.apps,
    queryFn: () => api.get<any[]>('/apps').then(r => r.data),
    refetchInterval: 30000,
  });

  const endSession = useMutation({
    mutationFn: (id: string) => api.delete(`/sessions/${id}`),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: qk.sessions });
      queryClient.invalidateQueries({ queryKey: qk.sessionHistory });
      showMsg('会话已结束');
    },
    onError: (err) => showMsg(apiError(err, '结束会话失败'), true),
  });

  const activeSessions = sessions?.filter(s => s.state === 'Active').length ?? 0;
  const disconnectedSessions = sessions?.filter(s => s.state === 'Disconnected').length ?? 0;
  const onlineServers = servers?.filter((s: any) => s.status === 'Online').length ?? 0;
  const totalServers = servers?.length ?? 0;
  const totalApps = apps?.length ?? 0;

  const stats: Stat[] = [
    {
      label: '活跃会话', value: activeSessions, icon: 'activity',
      color: '#4c8dff', tint: 'var(--primary-soft)',
      trend: cumulativeTrend(sessions?.filter(s => s.state === 'Active').map(s => s.connectedAt) ?? []),
    },
    {
      label: '断开会话', value: disconnectedSessions, icon: 'clock',
      color: '#fbbf24', tint: 'var(--warning-soft)',
      trend: cumulativeTrend(sessions?.filter(s => s.state === 'Disconnected').map(s => s.connectedAt) ?? []),
    },
    {
      label: '在线服务器', value: onlineServers, suffix: `/${totalServers}`, icon: 'servers',
      color: '#34d399', tint: 'var(--success-soft)',
      trend: flatTrend(onlineServers),
    },
    {
      label: '已发布应用', value: totalApps, icon: 'box',
      color: '#a78bfa', tint: 'var(--purple-soft)',
      trend: flatTrend(totalApps),
    },
  ];

  // 光标跟随光晕：写入 CSS 变量供 ::before 使用
  const handleStatMove = (e: React.MouseEvent<HTMLDivElement>) => {
    const rect = e.currentTarget.getBoundingClientRect();
    e.currentTarget.style.setProperty('--mx', `${e.clientX - rect.left}px`);
    e.currentTarget.style.setProperty('--my', `${e.clientY - rect.top}px`);
  };

  return (
    <div className="page">
      {message && (
        <div className={`toast${isError ? ' error' : ''}`} role="status">
          <Icon name={isError ? 'alert' : 'check'} />
          {message}
        </div>
      )}
      <div className="page-header">
        <div>
          <h1 className="page-title"><span className="text-shimmer">仪表盘</span></h1>
          <p className="page-subtitle">WinGate 远程桌面管理概览 · 数据自动刷新</p>
        </div>
        <button className="btn btn-primary" onClick={() => navigate('/remote')}>
          <PlusIcon />
          新建连接
        </button>
      </div>

      <div className="stat-grid">
        {stats.map(stat => (
          <div
            className="stat-card"
            key={stat.label}
            onMouseMove={handleStatMove}
            style={
              {
                '--stat-color': stat.color,
                '--stat-tint': stat.tint,
              } as React.CSSProperties
            }
          >
            <div className="stat-top">
              <div>
                <div className="stat-label">{stat.label}</div>
                <div className="stat-value" style={{ color: stat.color }}>
                  <AnimatedNumber value={stat.value} />
                  {stat.suffix && <span style={{ fontSize: 16, opacity: 0.6 }}>{stat.suffix}</span>}
                </div>
              </div>
              <span className="stat-icon" style={{ color: stat.color, background: stat.tint }}>
                <Icon name={stat.icon} />
              </span>
            </div>
            <div style={{ marginTop: 10, position: 'relative', zIndex: 1 }}>
              <Sparkline data={stat.trend} color={stat.color} />
            </div>
          </div>
        ))}
      </div>

      <div className="page-header" style={{ marginBottom: 14 }}>
        <div>
          <h2 style={{ fontSize: 16, fontWeight: 600, color: '#fff' }}>
            {showHistory ? '历史会话' : '会话列表'}
          </h2>
          <p className="page-subtitle">
            {showHistory
              ? '已结束的会话记录（最多 200 条）'
              : isAdmin ? '当前所有远程桌面会话' : '我的远程桌面会话'}
          </p>
        </div>
        {isAdmin && (
          <button
            className={`btn btn-sm ${showHistory ? 'btn-primary' : 'btn-ghost'}`}
            onClick={() => setShowHistory(v => !v)}
          >
            {showHistory ? '返回活跃会话' : '查看历史会话'}
          </button>
        )}
      </div>

      <div className="table-wrap">
        {(showHistory ? historyLoading : sessionsLoading) ? (
          <div className="loading"><span className="spinner" /> 正在加载会话...</div>
        ) : !(showHistory ? history : sessions)?.length ? (
          <div className="empty-state">
            <div className="empty-icon"><DesktopIcon /></div>
            <div className="empty-title">{showHistory ? '暂无历史会话' : '暂无活跃会话'}</div>
            <div className="empty-desc">
              {showHistory ? '结束的会话会出现在这里' : '点击「新建连接」开始一个远程桌面会话'}
            </div>
            {!showHistory && (
              <button className="btn btn-primary" style={{ marginTop: 20 }} onClick={() => navigate('/remote')}>
                <PlusIcon />
                新建连接
              </button>
            )}
          </div>
        ) : (
          <div className="table-scroll">
            <table className="data-table">
              <thead>
                <tr>
                  <th>会话 ID</th>
                  <th>状态</th>
                  <th>客户端 IP</th>
                  <th>连接时间</th>
                  <th style={{ textAlign: 'right' }}>操作</th>
                </tr>
              </thead>
              <tbody>
                {(showHistory ? history ?? [] : sessions ?? []).map(s => (
                  <tr key={s.id}>
                    <td><span className="code-chip">#{s.rdsSessionId}</span></td>
                    <td>
                      <span className={`badge ${stateTone(s.state)}`}>
                        <span className="status-dot" />
                        {s.state}
                      </span>
                    </td>
                    <td className="cell-mono">{s.clientIp || '—'}</td>
                    <td>{new Date(s.connectedAt).toLocaleString()}</td>
                    <td style={{ textAlign: 'right' }}>
                      {showHistory ? (
                        <span className="cell-muted">已结束</span>
                      ) : (
                        <button
                          className="link-btn danger"
                          onClick={() => confirm({
                            title: '结束会话',
                            message: `确定结束会话 #${s.rdsSessionId}？该操作会立即断开用户的远程连接。`,
                            confirmText: '结束会话',
                            danger: true,
                          }).then(ok => { if (ok) endSession.mutate(s.id); })}
                          disabled={endSession.isPending}
                        >
                          结束会话
                        </button>
                      )}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </div>
      {dialog}
    </div>
  );
}
