import { useState } from 'react';
import { useQuery, useMutation, useQueryClient } from '@tanstack/react-query';
import { api } from '../api/client';
import { qk } from '../api/queryKeys';
import { useToast, apiError } from '../hooks/useToast';
import { Icon, PlusIcon, SecurityIcon, SearchIcon, CloseIcon, CheckIcon, TrashIcon } from '../components/Icons';

interface BlacklistEntry {
  id: string;
  ipAddress: string;
  reason: string | null;
  isAutoBlocked: boolean;
  createdAt: string;
  expiresAt: string | null;
  failedAttemptCount: number;
}

interface IpStatus {
  isBlocked: boolean;
  recentFailedAttempts: number;
  blockExpiresAt: string | null;
}

const IPV4 = /^(25[0-5]|2[0-4]\d|1\d{2}|[1-9]?\d)(\.(25[0-5]|2[0-4]\d|1\d{2}|[1-9]?\d)){3}$/;

export default function Security() {
  const queryClient = useQueryClient();
  const [showModal, setShowModal] = useState(false);
  const [form, setForm] = useState({ ipAddress: '', reason: '', duration: '' });
  const { message, isError, showMsg } = useToast();
  const [checkIp, setCheckIp] = useState('');
  const [ipStatus, setIpStatus] = useState<IpStatus | null>(null);

  const { data: blacklist, isLoading } = useQuery({
    queryKey: qk.blacklist,
    queryFn: () => api.get<BlacklistEntry[]>('/security/blacklist').then(r => r.data),
    refetchInterval: 30000,
  });

  const addMutation = useMutation({
    mutationFn: (data: { ipAddress: string; reason?: string; blockDurationMinutes?: number }) =>
      api.post('/security/blacklist', data),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: qk.blacklist });
      setShowModal(false);
      setForm({ ipAddress: '', reason: '', duration: '' });
      showMsg('已添加到黑名单');
    },
    onError: (err) => showMsg(apiError(err, '添加失败'), true),
  });

  const removeMutation = useMutation({
    mutationFn: (id: string) => api.delete(`/security/blacklist/${id}`),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: qk.blacklist });
      showMsg('已移除');
    },
    onError: (err) => showMsg(apiError(err, '移除失败'), true),
  });

  const handleAdd = () => {
    const ip = form.ipAddress.trim();
    if (!ip) return showMsg('IP 地址不能为空', true);
    if (!IPV4.test(ip)) return showMsg('请输入合法的 IPv4 地址', true);
    const minutes = form.duration ? Number(form.duration) : undefined;
    if (minutes !== undefined && (!Number.isInteger(minutes) || minutes <= 0)) {
      return showMsg('封禁时长必须为正整数分钟', true);
    }
    addMutation.mutate({
      ipAddress: ip,
      reason: form.reason || undefined,
      blockDurationMinutes: minutes,
    });
  };

  const handleCheckIp = async () => {
    const ip = checkIp.trim();
    if (!ip) return;
    if (!IPV4.test(ip)) return showMsg('请输入合法的 IPv4 地址', true);
    try {
      const res = await api.get<IpStatus>('/security/ip-status', { params: { ip } });
      setIpStatus(res.data);
    } catch {
      showMsg('查询失败', true);
    }
  };

  const formatTime = (dt: string | null) => dt ? new Date(dt).toLocaleString() : '永久';

  return (
    <div className="page">
      <div className="page-header">
        <div>
          <h1 className="page-title">安全防护</h1>
          <p className="page-subtitle">IP 黑名单管理与暴力破解防护</p>
        </div>
        <button className="btn btn-primary" onClick={() => setShowModal(true)}>
          <PlusIcon />
          添加黑名单
        </button>
      </div>

      {message && (
        <div className={`toast${isError ? ' error' : ''}`} role="status">
          <Icon name={isError ? 'alert' : 'check'} />
          {message}
        </div>
      )}

      {/* IP 状态查询 */}
      <section className="card card-pad" style={{ marginBottom: 20 }}>
        <h2 style={{ fontSize: 16, fontWeight: 600, color: 'var(--text-primary)', marginBottom: 16, display: 'flex', alignItems: 'center', gap: 9 }}>
          <SearchIcon style={{ color: 'var(--primary)' }} />
          IP 状态查询
        </h2>
        <div className="actions" style={{ flexWrap: 'wrap' }}>
          <input
            className="input"
            style={{ maxWidth: 340 }}
            placeholder="输入 IP 地址..."
            value={checkIp}
            onChange={e => setCheckIp(e.target.value)}
            onKeyDown={e => e.key === 'Enter' && handleCheckIp()}
          />
          <button className="btn btn-primary" onClick={handleCheckIp}>
            <SearchIcon />
            查询
          </button>
        </div>
        {ipStatus && (
          <div style={{ display: 'flex', gap: 24, flexWrap: 'wrap', marginTop: 18, paddingTop: 18, borderTop: '1px solid var(--border)', fontSize: 13 }}>
            <div>
              <span className="cell-muted">封禁状态：</span>
              <span className={`badge ${ipStatus.isBlocked ? 'badge-danger' : 'badge-success'}`}>
                <span className="status-dot" />
                {ipStatus.isBlocked ? '已封禁' : '正常'}
              </span>
            </div>
            <div><span className="cell-muted">近期失败次数：</span><span className="cell-strong">{ipStatus.recentFailedAttempts}</span></div>
            {ipStatus.blockExpiresAt && (
              <div><span className="cell-muted">解封时间：</span><span className="cell-strong">{formatTime(ipStatus.blockExpiresAt)}</span></div>
            )}
          </div>
        )}
      </section>

      {/* 黑名单列表 */}
      <div className="page-header" style={{ marginBottom: 14 }}>
        <h2 style={{ fontSize: 16, fontWeight: 600, color: 'var(--text-primary)' }}>黑名单（{blacklist?.length ?? 0}）</h2>
      </div>

      {isLoading ? (
        <div className="loading"><span className="spinner" /> 正在加载...</div>
      ) : !blacklist?.length ? (
        <div className="card empty-state">
          <div className="empty-icon"><SecurityIcon /></div>
          <div className="empty-title">暂无封禁记录</div>
          <div className="empty-desc">系统运行正常，没有 IP 被封禁</div>
        </div>
      ) : (
        <div className="table-wrap">
          <div className="table-scroll">
            <table className="data-table">
              <thead>
                <tr>
                  <th>IP 地址</th>
                  <th>原因</th>
                  <th>类型</th>
                  <th>失败次数</th>
                  <th>创建时间</th>
                  <th>过期时间</th>
                  <th style={{ textAlign: 'right' }}>操作</th>
                </tr>
              </thead>
              <tbody>
                {blacklist.map(entry => (
                  <tr key={entry.id}>
                    <td className="cell-mono cell-strong">{entry.ipAddress}</td>
                    <td>{entry.reason || '-'}</td>
                    <td>
                      <span className={`badge ${entry.isAutoBlocked ? 'badge-warning' : 'badge-info'}`}>
                        {entry.isAutoBlocked ? '自动' : '手动'}
                      </span>
                    </td>
                    <td style={{ color: entry.failedAttemptCount > 5 ? 'var(--danger)' : undefined }}>
                      {entry.failedAttemptCount}
                    </td>
                    <td className="cell-muted">{formatTime(entry.createdAt)}</td>
                    <td className="cell-muted">{formatTime(entry.expiresAt)}</td>
                    <td style={{ textAlign: 'right' }}>
                      <button className="link-btn danger" onClick={() => removeMutation.mutate(entry.id)}
                        disabled={removeMutation.isPending}>
                        <TrashIcon style={{ width: 13, height: 13, verticalAlign: '-2px', marginRight: 3 }} />
                        移除
                      </button>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </div>
      )}

      {showModal && (
        <div className="modal-overlay" onClick={() => setShowModal(false)}>
          <div className="modal" onClick={e => e.stopPropagation()} role="dialog" aria-modal="true">
            <h3 className="modal-title">添加黑名单</h3>
            <p className="modal-desc">封禁指定 IP 的访问权限</p>
            <div className="form-stack">
              <div className="field">
                <label className="label">IP 地址 *</label>
                <input className="input" value={form.ipAddress}
                  onChange={e => setForm({ ...form, ipAddress: e.target.value })}
                  placeholder="例如：192.168.1.100" />
              </div>
              <div className="field">
                <label className="label">封禁原因</label>
                <input className="input" value={form.reason}
                  onChange={e => setForm({ ...form, reason: e.target.value })}
                  placeholder="可选" />
              </div>
              <div className="field">
                <label className="label">封禁时长（分钟，留空为永久）</label>
                <input className="input" type="number" value={form.duration}
                  onChange={e => setForm({ ...form, duration: e.target.value })}
                  placeholder="留空表示永久封禁" />
              </div>
            </div>
            <div className="modal-footer">
              <button className="btn btn-ghost" onClick={() => setShowModal(false)}>
                <CloseIcon />
                取消
              </button>
              <button className="btn btn-primary" onClick={handleAdd} disabled={addMutation.isPending}>
                <CheckIcon />
                {addMutation.isPending ? '添加中...' : '添加'}
              </button>
            </div>
          </div>
        </div>
      )}
    </div>
  );
}
