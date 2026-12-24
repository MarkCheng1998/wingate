import { useQuery, useMutation, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { api } from '../api/client';
import { qk } from '../api/queryKeys';
import { useToast, apiError } from '../hooks/useToast';
import { useConfirm } from '../components/ConfirmDialog';
import { Icon, PlusIcon, FarmsIcon, CloseIcon, CheckIcon, EditIcon, TrashIcon } from '../components/Icons';

interface Farm {
  id: string;
  name: string;
  description: string;
  loadBalancingMode: string;
  isEnabled: boolean;
  serverCount: number;
  totalSessions: number;
  createdAt: string;
}

interface Server {
  id: string;
  hostname: string;
  ipAddress: string;
  farmId: string | null;
  farmName: string | null;
}

interface FarmForm {
  name: string;
  description: string;
  loadBalancingMode: string;
}

const emptyForm: FarmForm = { name: '', description: '', loadBalancingMode: 'LeastSessions' };
const modeLabels: Record<string, string> = {
  LeastSessions: '最少会话',
  RoundRobin: '轮询',
  Random: '随机',
};

export default function Farms() {
  const queryClient = useQueryClient();
  const [showModal, setShowModal] = useState(false);
  const [editingId, setEditingId] = useState<string | null>(null);
  const [form, setForm] = useState<FarmForm>(emptyForm);
  const { message, isError, showMsg } = useToast();
  const { confirm, dialog } = useConfirm();
  const [assignServerId, setAssignServerId] = useState<string | null>(null);
  const [selectedFarmId, setSelectedFarmId] = useState('');

  const { data: farms, isLoading } = useQuery({
    queryKey: qk.farms,
    queryFn: () => api.get<Farm[]>('/farms').then(r => r.data),
    refetchInterval: 30000,
  });

  const { data: servers } = useQuery({
    queryKey: qk.servers,
    queryFn: () => api.get<Server[]>('/servers').then(r => r.data),
    refetchInterval: 30000,
  });

  const openCreate = () => {
    setEditingId(null);
    setForm(emptyForm);
    setShowModal(true);
  };

  const openEdit = (f: Farm) => {
    setEditingId(f.id);
    setForm({ name: f.name, description: f.description, loadBalancingMode: f.loadBalancingMode });
    setShowModal(true);
  };

  const createMutation = useMutation({
    mutationFn: (data: FarmForm) => api.post('/farms', data),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: qk.farms });
      setShowModal(false);
      showMsg('农场已创建');
    },
    onError: (err) => showMsg(apiError(err, '创建失败'), true),
  });

  const updateMutation = useMutation({
    mutationFn: ({ id, data }: { id: string; data: Partial<FarmForm> }) => api.put(`/farms/${id}`, data),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: qk.farms });
      setShowModal(false);
      showMsg('农场已更新');
    },
    onError: (err) => showMsg(apiError(err, '更新失败'), true),
  });

  const deleteMutation = useMutation({
    mutationFn: (id: string) => api.delete(`/farms/${id}`),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: qk.farms });
      showMsg('农场已删除');
    },
    onError: (err) => showMsg(apiError(err, '删除失败'), true),
  });

  const assignMutation = useMutation({
    mutationFn: ({ serverId, farmId }: { serverId: string; farmId: string }) =>
      api.post(`/servers/${serverId}/assign-farm`, { farmId }),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: qk.servers });
      queryClient.invalidateQueries({ queryKey: qk.farms });
      setAssignServerId(null);
      showMsg('服务器已分配');
    },
    onError: (err) => showMsg(apiError(err, '分配失败'), true),
  });

  const unassignMutation = useMutation({
    mutationFn: (serverId: string) => api.post(`/servers/${serverId}/unassign-farm`),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: qk.servers });
      queryClient.invalidateQueries({ queryKey: qk.farms });
      showMsg('已取消分配');
    },
    onError: (err) => showMsg(apiError(err, '取消分配失败'), true),
  });

  const handleSubmit = () => {
    if (!form.name.trim()) return showMsg('农场名称不能为空', true);
    if (editingId) updateMutation.mutate({ id: editingId, data: form });
    else createMutation.mutate(form);
  };

  return (
    <div className="page">
      <div className="page-header">
        <div>
          <h1 className="page-title">服务器农场</h1>
          <p className="page-subtitle">管理服务器组与负载均衡策略</p>
        </div>
        <button className="btn btn-primary" onClick={openCreate}>
          <PlusIcon />
          创建农场
        </button>
      </div>

      {message && (
        <div className={`toast${isError ? ' error' : ''}`} role="status">
          <Icon name={isError ? 'alert' : 'check'} />
          {message}
        </div>
      )}

      {isLoading ? (
        <div className="loading"><span className="spinner" /> 正在加载...</div>
      ) : !farms?.length ? (
        <div className="card empty-state">
          <div className="empty-icon"><FarmsIcon /></div>
          <div className="empty-title">暂无农场</div>
          <div className="empty-desc">创建服务器农场以实现负载均衡</div>
          <button className="btn btn-primary" style={{ marginTop: 20 }} onClick={openCreate}>
            <PlusIcon />
            创建农场
          </button>
        </div>
      ) : (
        <div className="table-wrap">
          <div className="table-scroll">
            <table className="data-table">
              <thead>
                <tr>
                  <th>名称</th>
                  <th>负载均衡</th>
                  <th>服务器数</th>
                  <th>总会话</th>
                  <th>状态</th>
                  <th style={{ textAlign: 'right' }}>操作</th>
                </tr>
              </thead>
              <tbody>
                {farms.map(f => (
                  <tr key={f.id}>
                    <td>
                      <div className="cell-strong">{f.name}</div>
                      {f.description && <div className="cell-muted" style={{ fontSize: 12 }}>{f.description}</div>}
                    </td>
                    <td><span className="badge badge-info">{modeLabels[f.loadBalancingMode] ?? f.loadBalancingMode}</span></td>
                    <td style={{ color: 'var(--success)', fontWeight: 600 }}>{f.serverCount}</td>
                    <td>{f.totalSessions}</td>
                    <td>
                      <span className={`badge ${f.isEnabled ? 'badge-success' : ''}`}>
                        <span className="status-dot" />
                        {f.isEnabled ? '启用' : '禁用'}
                      </span>
                    </td>
                    <td>
                      <div className="actions" style={{ justifyContent: 'flex-end' }}>
                        <button className="link-btn" onClick={() => openEdit(f)}>
                          <EditIcon style={{ width: 13, height: 13, verticalAlign: '-2px', marginRight: 3 }} />
                          编辑
                        </button>
                        <button className="link-btn danger"
                          onClick={() => confirm({
                            title: '删除农场',
                            message: `确定删除农场「${f.name}」？此操作不可撤销。`,
                            confirmText: '删除',
                            danger: true,
                          }).then(ok => { if (ok) deleteMutation.mutate(f.id); })}>
                          <TrashIcon style={{ width: 13, height: 13, verticalAlign: '-2px', marginRight: 3 }} />
                          删除
                        </button>
                      </div>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </div>
      )}

      {/* 服务器分配 */}
      {farms && farms.length > 0 && (
        <div style={{ marginTop: 32 }}>
          <div className="page-header" style={{ marginBottom: 14 }}>
            <h2 style={{ fontSize: 16, fontWeight: 600, color: 'var(--text-primary)' }}>服务器分配</h2>
          </div>
          <div className="table-wrap">
            <div className="table-scroll">
              <table className="data-table">
                <thead>
                  <tr>
                    <th>服务器</th>
                    <th>IP</th>
                    <th>当前农场</th>
                    <th style={{ textAlign: 'right' }}>操作</th>
                  </tr>
                </thead>
                <tbody>
                  {servers?.map(s => (
                    <tr key={s.id}>
                      <td className="cell-strong">{s.hostname}</td>
                      <td className="cell-mono">{s.ipAddress}</td>
                      <td>{s.farmName || <span className="cell-muted">未分配</span>}</td>
                      <td>
                        <div className="actions" style={{ justifyContent: 'flex-end', flexWrap: 'wrap' }}>
                          {s.farmId ? (
                            <button className="link-btn danger" onClick={() => unassignMutation.mutate(s.id)}>取消分配</button>
                          ) : assignServerId === s.id ? (
                            <>
                              <select className="input" style={{ width: 'auto', minWidth: 140, padding: '5px 8px', fontSize: 12 }}
                                value={selectedFarmId} onChange={e => setSelectedFarmId(e.target.value)}>
                                <option value="">选择农场...</option>
                                {farms.map(f => <option key={f.id} value={f.id}>{f.name}</option>)}
                              </select>
                              <button className="link-btn" style={{ color: 'var(--success)' }}
                                onClick={() => selectedFarmId && assignMutation.mutate({ serverId: s.id, farmId: selectedFarmId })}
                                disabled={!selectedFarmId || assignMutation.isPending}>
                                确认
                              </button>
                              <button className="link-btn muted" onClick={() => setAssignServerId(null)}>取消</button>
                            </>
                          ) : (
                            <button className="link-btn" onClick={() => { setAssignServerId(s.id); setSelectedFarmId(''); }}>
                              分配到农场
                            </button>
                          )}
                        </div>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </div>
        </div>
      )}

      {showModal && (
        <div className="modal-overlay" onClick={() => setShowModal(false)}>
          <div className="modal" onClick={e => e.stopPropagation()} role="dialog" aria-modal="true">
            <h3 className="modal-title">{editingId ? '编辑农场' : '创建农场'}</h3>
            <p className="modal-desc">配置服务器组与负载均衡策略</p>
            <div className="form-stack">
              <div className="field">
                <label className="label">名称 *</label>
                <input className="input" value={form.name}
                  onChange={e => setForm({ ...form, name: e.target.value })} placeholder="例如：主生产农场" />
              </div>
              <div className="field">
                <label className="label">描述</label>
                <input className="input" value={form.description}
                  onChange={e => setForm({ ...form, description: e.target.value })} placeholder="可选描述" />
              </div>
              <div className="field">
                <label className="label">负载均衡模式</label>
                <select className="input" value={form.loadBalancingMode}
                  onChange={e => setForm({ ...form, loadBalancingMode: e.target.value })}>
                  <option value="LeastSessions">最少会话</option>
                  <option value="RoundRobin">轮询</option>
                  <option value="Random">随机</option>
                </select>
              </div>
            </div>
            <div className="modal-footer">
              <button className="btn btn-ghost" onClick={() => setShowModal(false)}>
                <CloseIcon />
                取消
              </button>
              <button className="btn btn-primary" onClick={handleSubmit}
                disabled={createMutation.isPending || updateMutation.isPending}>
                <CheckIcon />
                {editingId ? '保存' : '创建'}
              </button>
            </div>
          </div>
        </div>
      )}
      {dialog}
    </div>
  );
}
