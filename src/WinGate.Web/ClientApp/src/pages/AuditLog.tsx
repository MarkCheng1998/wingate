import { useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { api } from '../api/client';
import { qk } from '../api/queryKeys';
import { AuditIcon, ChevronLeftIcon, ChevronRightIcon } from '../components/Icons';

interface AuditEntry {
  id: string;
  userId: string;
  event: string;
  details: string;
  ipAddress: string;
  isSuccessful: boolean;
  timestamp: string;
}

interface AuditResponse {
  items: AuditEntry[];
  pagination: {
    page: number;
    pageSize: number;
    total: number;
    totalPages: number;
  };
}

const eventCategories: Record<string, string> = {
  'User.Login': '🔐 认证',
  'User.Register': '🔐 认证',
  'User.RoleChange': '👥 用户',
  'User.StatusChange': '👥 用户',
  'User.ConfigChange': '👥 用户',
  'User.PasswordReset': '👥 用户',
  'User.Delete': '👥 用户',
  'App.Create': '📦 应用',
  'App.Update': '📦 应用',
  'App.Delete': '📦 应用',
  'App.Toggle': '📦 应用',
  'Session.End': '🖥️ 会话',
};

const categoryFor = (ev: string) => eventCategories[ev] || '📋 其他';

export default function AuditLog() {
  const [page, setPage] = useState(1);
  const [eventFilter, setEventFilter] = useState('');
  const pageSize = 30;

  const { data: eventTypes } = useQuery({
    queryKey: qk.auditEventTypes,
    queryFn: () => api.get<string[]>('/audit/event-types').then(r => r.data),
  });

  const { data, isLoading, isFetching, isError, error, refetch } = useQuery({
    queryKey: qk.audit(page, eventFilter),
    queryFn: () =>
      api.get<AuditResponse>('/audit', {
        params: { page, pageSize, eventType: eventFilter || undefined },
      }).then(r => r.data),
  });

  const items = data?.items || [];
  const pagination = data?.pagination;

  return (
    <div className="page">
      <div className="page-header">
        <div>
          <h1 className="page-title">审计日志</h1>
          <p className="page-subtitle">
            系统操作记录 · 共 {pagination?.total ?? 0} 条
            {isFetching && <span style={{ marginLeft: 10 }}>· 刷新中...</span>}
          </p>
        </div>
      </div>

      <div style={{ display: 'flex', gap: 12, marginBottom: 16, flexWrap: 'wrap', alignItems: 'center' }}>
        <label className="label" htmlFor="event-filter">事件类型</label>
        <select
          id="event-filter"
          className="input"
          style={{ width: 'auto', minWidth: 200, padding: '8px 12px' }}
          value={eventFilter}
          onChange={e => { setEventFilter(e.target.value); setPage(1); }}
        >
          <option value="">全部类型</option>
          {eventTypes?.map(t => (
            <option key={t} value={t}>{categoryFor(t)} — {t}</option>
          ))}
        </select>
      </div>

      {isLoading ? (
        <div className="loading"><span className="spinner" /> 正在加载...</div>
      ) : isError ? (
        <div className="card empty-state">
          <div className="empty-icon"><AuditIcon /></div>
          <div className="empty-title">加载失败</div>
          <div className="empty-desc">
            {(error as any)?.response?.data?.error || '请检查网络连接或访问权限后重试'}
          </div>
          <button className="btn btn-primary" style={{ marginTop: 20 }} onClick={() => refetch()}>
            重试
          </button>
        </div>
      ) : !items.length ? (
        <div className="card empty-state">
          <div className="empty-icon"><AuditIcon /></div>
          <div className="empty-title">暂无审计记录</div>
          <div className="empty-desc">
            {eventFilter ? '当前过滤条件下无结果' : '系统操作记录将在用户活动后自动生成'}
          </div>
        </div>
      ) : (
        <>
          <div className="table-wrap">
            <div className="table-scroll">
              <table className="data-table">
                <thead>
                  <tr>
                    <th>时间</th>
                    <th>类型</th>
                    <th>详情</th>
                    <th>用户 ID</th>
                    <th>IP</th>
                    <th>结果</th>
                  </tr>
                </thead>
                <tbody>
                  {items.map(e => (
                    <tr key={e.id}>
                      <td style={{ whiteSpace: 'nowrap' }}>{new Date(e.timestamp).toLocaleString()}</td>
                      <td><span className="badge badge-info">{e.event}</span></td>
                      <td style={{ maxWidth: 320 }}>{e.details}</td>
                      <td>
                        <span className="code-chip">{e.userId ? e.userId.slice(0, 8) : '—'}</span>
                      </td>
                      <td className="cell-mono cell-muted">{e.ipAddress}</td>
                      <td>
                        <span className={`badge ${e.isSuccessful ? 'badge-success' : 'badge-danger'}`}>
                          <span className="status-dot" />
                          {e.isSuccessful ? '成功' : '失败'}
                        </span>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </div>

          {pagination && pagination.totalPages > 1 && (
            <div style={{ display: 'flex', justifyContent: 'center', alignItems: 'center', gap: 8, marginTop: 20, flexWrap: 'wrap' }}>
              <button
                className="btn btn-ghost btn-sm"
                onClick={() => setPage(p => Math.max(1, p - 1))}
                disabled={page <= 1}
              >
                <ChevronLeftIcon />
                上一页
              </button>
              {Array.from({ length: Math.min(pagination.totalPages, 7) }, (_, i) => {
                const start = Math.max(1, Math.min(page - 3, pagination.totalPages - 6));
                const p = start + i;
                if (p > pagination.totalPages) return null;
                return (
                  <button
                    key={p}
                    className={`btn btn-sm ${p === page ? 'btn-primary' : 'btn-ghost'}`}
                    onClick={() => setPage(p)}
                    style={{ minWidth: 34 }}
                  >
                    {p}
                  </button>
                );
              })}
              <button
                className="btn btn-ghost btn-sm"
                onClick={() => setPage(p => Math.min(pagination.totalPages, p + 1))}
                disabled={page >= pagination.totalPages}
              >
                下一页
                <ChevronRightIcon />
              </button>
              <span className="cell-muted" style={{ fontSize: 12, marginLeft: 8 }}>
                第 {page}/{pagination.totalPages} 页
              </span>
            </div>
          )}
        </>
      )}
    </div>
  );
}
