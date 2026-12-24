import { useQuery, useMutation, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { api } from '../api/client';
import { qk } from '../api/queryKeys';
import { useToast, apiError } from '../hooks/useToast';
import { useConfirm } from '../components/ConfirmDialog';
import { useCurrentUser } from '../hooks/useCurrentUser';
import FleetTopology, { type FleetNode } from '../components/FleetTopology';
import {
  Icon, PlusIcon, HeartbeatIcon,
  CheckIcon, CloseIcon, ServersIcon, DashboardIcon,
} from '../components/Icons';

interface Server {
  id: string;
  hostname: string;
  ipAddress: string;
  port: number;
  maxSessions: number;
  currentSessions: number;
  status: string;
  lastHeartbeat: string;
  createdAt: string;
  farmId: string | null;
  farmName: string | null;
  weight: number;
}

interface ServerForm {
  hostname: string;
  ipAddress: string;
  port: number;
  maxSessions: number;
}

const emptyForm: ServerForm = { hostname: '', ipAddress: '', port: 3389, maxSessions: 50 };

interface ServerMetrics {
  totalSessions: number;
  activeSessions: number;
  disconnectedSessions: number;
  timestamp: string;
}

function statusTone(s: string) {
  if (s === 'Online') return 'badge-success';
  if (s === 'Maintenance') return 'badge-warning';
  return 'badge-danger';
}

export default function Servers() {
  const queryClient = useQueryClient();
  const { isAdmin } = useCurrentUser();
  const [showModal, setShowModal] = useState(false);
  const [editingId, setEditingId] = useState<string | null>(null);
  const [form, setForm] = useState<ServerForm>(emptyForm);
  const [view, setView] = useState<'topology' | 'list'>('topology');
  const [selectedNodeId, setSelectedNodeId] = useState<string | null>(null);
  const { message, isError, showMsg } = useToast();
  const { confirm, dialog } = useConfirm();

  const { data: servers, isLoading } = useQuery({
    queryKey: qk.servers,
    queryFn: () => api.get<Server[]>('/servers').then(r => r.data),
    refetchInterval: 15000,
  });

  const openCreate = () => {
    setEditingId(null);
    setForm(emptyForm);
    setShowModal(true);
  };

  const openEdit = (s: Server) => {
    setEditingId(s.id);
    setForm({ hostname: s.hostname, ipAddress: s.ipAddress, port: s.port, maxSessions: s.maxSessions });
    setShowModal(true);
  };

  const createMutation = useMutation({
    mutationFn: (data: ServerForm) => api.post('/servers', data),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: qk.servers });
      setShowModal(false);
      showMsg('服务器已添加');
    },
    onError: (err) => showMsg(apiError(err, '添加失败，请检查输入'), true),
  });

  const updateMutation = useMutation({
    mutationFn: ({ id, data }: { id: string; data: Partial<ServerForm> }) =>
      api.put(`/servers/${id}`, data),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: qk.servers });
      setShowModal(false);
      showMsg('服务器已更新');
    },
    onError: (err) => showMsg(apiError(err, '更新失败'), true),
  });

  const deleteMutation = useMutation({
    mutationFn: (id: string) => api.delete(`/servers/${id}`),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: qk.servers });
      showMsg('服务器已移除');
    },
    onError: (err) => showMsg(apiError(err, '移除失败'), true),
  });

  const heartbeatMutation = useMutation({
    mutationFn: (id: string) => api.post(`/servers/${id}/heartbeat`),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: qk.servers });
      showMsg('心跳已发送');
    },
    onError: (err) => showMsg(apiError(err, '心跳发送失败'), true),
  });

  const handleSubmit = () => {
    if (!form.hostname.trim() || !form.ipAddress.trim()) {
      showMsg('主机名和 IP 地址不能为空', true);
      return;
    }
    if (editingId) {
      updateMutation.mutate({ id: editingId, data: form });
    } else {
      createMutation.mutate(form);
    }
  };

  return (
    <div className="page">
      <div className="page-header">
        <div>
          <h1 className="page-title"><span className="text-shimmer">服务器管理</span></h1>
          <p className="page-subtitle">
            {isAdmin ? 'RDS 集群实时态势与节点管理' : 'RDS 集群实时运行状态'}
          </p>
        </div>
        <div className="actions">
          <div className="view-switch" role="tablist" aria-label="视图切换">
            <button
              className={`view-switch-btn${view === 'topology' ? ' active' : ''}`}
              onClick={() => setView('topology')}
              role="tab"
              aria-selected={view === 'topology'}
            >
              <DashboardIcon /> 态势图
            </button>
            <button
              className={`view-switch-btn${view === 'list' ? ' active' : ''}`}
              onClick={() => setView('list')}
              role="tab"
              aria-selected={view === 'list'}
            >
              <ServersIcon /> 列表
            </button>
          </div>
          {isAdmin && (
            <button className="btn btn-primary" onClick={openCreate}>
              <PlusIcon />
              添加服务器
            </button>
          )}
        </div>
      </div>

      {message && (
        <div className={`toast${isError ? ' error' : ''}`} role="status">
          <Icon name={isError ? 'alert' : 'check'} />
          {message}
        </div>
      )}

      {isLoading ? (
        <div className="loading"><span className="spinner" /> 正在加载...</div>
      ) : !servers?.length ? (
        <div className="card empty-state">
          <div className="empty-icon"><ServersIcon /></div>
          <div className="empty-title">暂无服务器</div>
          <div className="empty-desc">
            {isAdmin ? '添加 RDS 服务器以开始管理远程桌面会话' : '管理员尚未添加 RDS 服务器'}
          </div>
          {isAdmin && (
            <button className="btn btn-primary" style={{ marginTop: 20 }} onClick={openCreate}>
              <PlusIcon />
              添加服务器
            </button>
          )}
        </div>
      ) : view === 'topology' ? (
        <FleetView
          servers={servers}
          selectedId={selectedNodeId}
          onSelect={setSelectedNodeId}
          onHeartbeat={id => heartbeatMutation.mutate(id)}
          onEdit={openEdit}
          isAdmin={isAdmin}
        />
      ) : (
        <div className="table-wrap">
          <div className="table-scroll">
            <table className="data-table">
              <thead>
                <tr>
                  <th>主机名</th>
                  <th>IP 地址</th>
                  <th>状态</th>
                  <th>会话</th>
                  <th>最大</th>
                  <th>农场</th>
                  <th>最后心跳</th>
                  <th style={{ textAlign: 'right' }}>操作</th>
                </tr>
              </thead>
              <tbody>
                {servers.map(s => (
                  <tr key={s.id}>
                    <td className="cell-strong">{s.hostname}</td>
                    <td className="cell-mono">{s.ipAddress}:{s.port}</td>
                    <td>
                      <span className={`badge ${statusTone(s.status)}`}>
                        <span className="status-dot" />
                        {s.status}
                      </span>
                    </td>
                    <td style={{ color: 'var(--success)', fontWeight: 600 }}>{s.currentSessions}</td>
                    <td className="cell-muted">{s.maxSessions}</td>
                    <td>{s.farmName || <span className="cell-muted">未分配</span>}</td>
                    <td className="cell-muted">
                      {s.lastHeartbeat ? new Date(s.lastHeartbeat).toLocaleString() : '从未心跳'}
                    </td>
                    <td>
                      <div className="actions" style={{ justifyContent: 'flex-end' }}>
                        <button className="icon-btn" title="发送心跳" onClick={() => heartbeatMutation.mutate(s.id)}>
                          <HeartbeatIcon />
                        </button>
                        {isAdmin && (
                          <>
                            <button className="link-btn" onClick={() => openEdit(s)}>编辑</button>
                            <button
                              className="link-btn danger"
                              onClick={() => confirm({
                                title: '移除服务器',
                                message: `确定移除服务器「${s.hostname}」？其上的会话与农场关联将一并失效。`,
                                confirmText: '移除',
                                danger: true,
                              }).then(ok => { if (ok) deleteMutation.mutate(s.id); })}
                            >
                              移除
                            </button>
                          </>
                        )}
                      </div>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </div>
      )}

      {/* 编辑/添加弹窗：仅管理员可触达 */}
      {isAdmin && showModal && (
        <div className="modal-overlay" onClick={() => setShowModal(false)}>
          <div className="modal" onClick={e => e.stopPropagation()} role="dialog" aria-modal="true">
            <h3 className="modal-title">{editingId ? '编辑服务器' : '添加服务器'}</h3>
            <p className="modal-desc">配置 RDS 节点的基本连接信息</p>
            <div className="form-stack">
              <div className="field">
                <label className="label">主机名</label>
                <input
                  className="input"
                  value={form.hostname}
                  onChange={e => setForm({ ...form, hostname: e.target.value })}
                  placeholder="例如: RDS-SRV-01"
                />
              </div>
              <div className="field">
                <label className="label">IP 地址</label>
                <input
                  className="input"
                  value={form.ipAddress}
                  onChange={e => setForm({ ...form, ipAddress: e.target.value })}
                  placeholder="例如: 192.168.1.100"
                />
              </div>
              <div className="form-grid">
                <div className="field">
                  <label className="label">端口</label>
                  <input
                    className="input"
                    type="number"
                    value={form.port}
                    onChange={e => setForm({ ...form, port: parseInt(e.target.value) || 3389 })}
                  />
                </div>
                <div className="field">
                  <label className="label">最大会话数</label>
                  <input
                    className="input"
                    type="number"
                    value={form.maxSessions}
                    onChange={e => setForm({ ...form, maxSessions: parseInt(e.target.value) || 50 })}
                  />
                </div>
              </div>
            </div>
            <div className="modal-footer">
              <button className="btn btn-ghost" onClick={() => setShowModal(false)}>
                <CloseIcon />
                取消
              </button>
              <button
                className="btn btn-primary"
                onClick={handleSubmit}
                disabled={createMutation.isPending || updateMutation.isPending}
              >
                <CheckIcon />
                {editingId ? '保存' : '添加'}
              </button>
            </div>
          </div>
        </div>
      )}
      {dialog}
    </div>
  );
}

/** 集群态势视图：指标条 + 拓扑图 + 节点详情 */
function FleetView({
  servers, selectedId, onSelect, onHeartbeat, onEdit, isAdmin,
}: {
  servers: Server[];
  selectedId: string | null;
  onSelect: (id: string) => void;
  onHeartbeat: (id: string) => void;
  onEdit: (s: Server) => void;
  isAdmin: boolean;
}) {
  const nodes: FleetNode[] = servers.map(s => ({
    id: s.id,
    hostname: s.hostname,
    ipAddress: s.ipAddress,
    port: s.port,
    maxSessions: s.maxSessions,
    currentSessions: s.currentSessions,
    status: s.status,
    lastHeartbeat: s.lastHeartbeat || null,
    farmName: s.farmName,
    weight: s.weight,
  }));

  const online = nodes.filter(n => n.status === 'Online').length;
  const alerts = nodes.filter(n => n.status !== 'Online').length;
  const totalSessions = nodes.reduce((sum, n) => sum + n.currentSessions, 0);
  const totalCapacity = nodes.reduce((sum, n) => sum + n.maxSessions, 0);
  const loadPct = totalCapacity > 0 ? Math.round((totalSessions / totalCapacity) * 100) : 0;
  const onlinePct = nodes.length > 0 ? Math.round((online / nodes.length) * 100) : 0;

  const selected = nodes.find(n => n.id === selectedId);
  const selectedServer = servers.find(s => s.id === selectedId);

  // 选中节点时读取服务端真实指标（非 Windows / WMI 不可用时后端返回 0）
  const { data: liveMetrics } = useQuery({
    queryKey: ['serverMetrics', selectedId],
    queryFn: () => api.get<ServerMetrics>(`/servers/${selectedId}/metrics`).then(r => r.data),
    enabled: !!selectedId,
    staleTime: 10_000,
  });

  const metrics = [
    { label: '在线节点', value: `${online}`, suffix: `/${nodes.length}`, sub: `可用率 ${onlinePct}%`, color: 'var(--success)' },
    { label: '活跃会话', value: `${totalSessions}`, suffix: '', sub: `总容量 ${totalCapacity}`, color: 'var(--primary)' },
    { label: '集群负载', value: `${loadPct}`, suffix: '%', sub: loadPct > 85 ? '接近饱和' : '运行平稳', color: loadPct > 85 ? 'var(--danger)' : 'var(--purple)' },
    { label: '告警节点', value: `${alerts}`, suffix: '', sub: alerts > 0 ? '需要关注' : '全部正常', color: alerts > 0 ? 'var(--warning)' : 'var(--success)' },
  ];

  return (
    <>
      <div className="fleet-metrics">
        {metrics.map(m => (
          <div className="fleet-metric" key={m.label} style={{ ['--metric-color' as string]: m.color }}>
            <div className="fleet-metric-label">{m.label}</div>
            <div className="fleet-metric-value">
              {m.value}<small>{m.suffix}</small>
            </div>
            <div className="fleet-metric-sub">{m.sub}</div>
          </div>
        ))}
      </div>

      <FleetTopology nodes={nodes} selectedId={selectedId} onSelect={onSelect} />

      {selected && selectedServer && (
        <div className="fleet-detail">
          <div className="fleet-detail-head">
            <div className="fleet-detail-title">
              <Icon name="servers" size={16} /> {selected.hostname}
            </div>
            <div className="actions">
              <span className={`badge ${statusTone(selected.status)}`}>
                <span className="status-dot" />{selected.status}
              </span>
              <button className="btn btn-ghost" onClick={() => onHeartbeat(selected.id)}>
                <HeartbeatIcon /> 发送心跳
              </button>
              {isAdmin && (
                <button className="link-btn" onClick={() => onEdit(selectedServer)}>编辑</button>
              )}
            </div>
          </div>
          <dl className="fleet-detail-grid">
            <div className="fleet-detail-item">
              <dt>IP 地址</dt><dd className="cell-mono">{selected.ipAddress}:{selected.port}</dd>
            </div>
            <div className="fleet-detail-item">
              <dt>所属农场</dt><dd>{selected.farmName || '未分配'}</dd>
            </div>
            <div className="fleet-detail-item">
              <dt>会话负载</dt>
              <dd>
                {selected.currentSessions} / {selected.maxSessions}
                <div className="fleet-load-bar">
                  <div
                    className="fleet-load-fill"
                    style={{ width: `${selected.maxSessions > 0 ? (selected.currentSessions / selected.maxSessions) * 100 : 0}%` }}
                  />
                </div>
              </dd>
            </div>
            <div className="fleet-detail-item">
              <dt>节点权重</dt><dd>{selected.weight}</dd>
            </div>
            <div className="fleet-detail-item">
              <dt>实时指标</dt>
              <dd>
                {liveMetrics
                  ? `总 ${liveMetrics.totalSessions} / 活跃 ${liveMetrics.activeSessions} / 断开 ${liveMetrics.disconnectedSessions}`
                  : '加载中或不可用'}
              </dd>
            </div>
            <div className="fleet-detail-item">
              <dt>最后心跳</dt>
              <dd>{selected.lastHeartbeat ? new Date(selected.lastHeartbeat).toLocaleString() : '从未心跳'}</dd>
            </div>
          </dl>
        </div>
      )}
    </>
  );
}
