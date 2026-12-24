import { useQuery, useMutation, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { api } from '../api/client';
import { qk } from '../api/queryKeys';
import { useToast, apiError } from '../hooks/useToast';
import { useConfirm } from '../components/ConfirmDialog';
import { useCurrentUser } from '../hooks/useCurrentUser';
import {
  Icon, PlusIcon, CheckIcon, CloseIcon, AppsIcon,
} from '../components/Icons';

interface PublishedApp {
  id: string;
  name: string;
  displayName: string;
  executablePath: string;
  commandLine?: string;
  iconPath?: string;
  isEnabled: boolean;
  createdAt: string;
  activeSessionCount: number;
}

interface AppForm {
  name: string;
  displayName: string;
  executablePath: string;
  commandLine: string;
  iconPath: string;
}

const emptyForm: AppForm = {
  name: '', displayName: '', executablePath: '', commandLine: '', iconPath: '',
};

export default function Apps() {
  const queryClient = useQueryClient();
  const navigate = useNavigate();
  const { isAdmin } = useCurrentUser();
  const [showModal, setShowModal] = useState(false);
  const [editingId, setEditingId] = useState<string | null>(null);
  const [form, setForm] = useState<AppForm>(emptyForm);
  const { message, isError, showMsg } = useToast();
  const { confirm, dialog } = useConfirm();
  const [launchApp, setLaunchApp] = useState<PublishedApp | null>(null);
  const [launchUsername, setLaunchUsername] = useState('');
  const [launchPassword, setLaunchPassword] = useState('');
  const [launchError, setLaunchError] = useState('');

  const { data: apps, isLoading } = useQuery({
    queryKey: qk.apps,
    queryFn: () => api.get<PublishedApp[]>('/apps').then(r => r.data),
  });

  const openCreate = () => {
    setEditingId(null);
    setForm(emptyForm);
    setShowModal(true);
  };

  const openEdit = (a: PublishedApp) => {
    setEditingId(a.id);
    setForm({
      name: a.name,
      displayName: a.displayName,
      executablePath: a.executablePath,
      commandLine: a.commandLine || '',
      iconPath: a.iconPath || '',
    });
    setShowModal(true);
  };

  const createMutation = useMutation({
    mutationFn: (data: AppForm) => api.post('/apps', data),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: qk.apps });
      setShowModal(false);
      showMsg('应用已发布');
    },
    onError: (err) => showMsg(apiError(err, '发布失败'), true),
  });

  const updateMutation = useMutation({
    mutationFn: ({ id, data }: { id: string; data: Partial<AppForm> & { isEnabled?: boolean } }) =>
      api.put(`/apps/${id}`, data),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: qk.apps });
      setShowModal(false);
      showMsg('应用已更新');
    },
    onError: (err) => showMsg(apiError(err, '更新失败'), true),
  });

  const deleteMutation = useMutation({
    mutationFn: (id: string) => api.delete(`/apps/${id}`),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: qk.apps });
      showMsg('应用已删除');
    },
    onError: (err) => showMsg(apiError(err, '删除失败'), true),
  });

  const toggleMutation = useMutation({
    mutationFn: (id: string) => api.patch(`/apps/${id}/toggle`),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: qk.apps });
      showMsg('状态已切换');
    },
    onError: (err) => showMsg(apiError(err, '状态切换失败'), true),
  });

  const launchMutation = useMutation({
    mutationFn: ({ id, username, password }: { id: string; username: string; password: string }) =>
      api.post(`/apps/${id}/launch`, { appId: id, username, password, width: 1280, height: 720 }),
    onSuccess: res => {
      setLaunchApp(null);
      setLaunchUsername('');
      setLaunchPassword('');
      navigate('/remote-app', { state: res.data });
    },
    onError: (err: any) => setLaunchError(err?.response?.data?.error || '启动失败'),
  });

  const handleLaunch = () => {
    if (!launchApp) return;
    if (!launchUsername.trim() || !launchPassword.trim()) {
      setLaunchError('用户名和密码不能为空');
      return;
    }
    launchMutation.mutate({ id: launchApp.id, username: launchUsername, password: launchPassword });
  };

  const handleSubmit = () => {
    if (!form.name.trim() || !form.displayName.trim() || !form.executablePath.trim()) {
      showMsg('名称、显示名和可执行文件路径不能为空', true);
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
          <h1 className="page-title">应用管理</h1>
          <p className="page-subtitle">
            {isAdmin ? '管理已发布的远程应用' : '选择应用启动远程会话'}
          </p>
        </div>
        {isAdmin && (
          <button className="btn btn-primary" onClick={openCreate}>
            <PlusIcon />
            发布应用
          </button>
        )}
      </div>

      {message && (
        <div className={`toast${isError ? ' error' : ''}`} role="status">
          <Icon name={isError ? 'alert' : 'check'} />
          {message}
        </div>
      )}

      {isLoading ? (
        <div className="loading"><span className="spinner" /> 正在加载...</div>
      ) : !apps?.length ? (
        <div className="card empty-state">
          <div className="empty-icon"><AppsIcon /></div>
          <div className="empty-title">暂无已发布应用</div>
          <div className="empty-desc">
            {isAdmin ? '发布应用程序，让用户无需完整桌面即可使用特定软件' : '管理员尚未发布应用，请稍后再试'}
          </div>
          {isAdmin && (
            <button className="btn btn-primary" style={{ marginTop: 20 }} onClick={openCreate}>
              <PlusIcon />
              发布应用
            </button>
          )}
        </div>
      ) : (
        <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fill, minmax(300px, 1fr))', gap: 16 }}>
          {apps.map(app => (
            <div className="card card-pad" key={app.id} style={{ transition: 'transform 160ms, box-shadow 160ms' }}
              onMouseEnter={e => { e.currentTarget.style.transform = 'translateY(-3px)'; e.currentTarget.style.boxShadow = 'var(--shadow)'; }}
              onMouseLeave={e => { e.currentTarget.style.transform = ''; e.currentTarget.style.boxShadow = ''; }}>
              <div style={{ display: 'flex', alignItems: 'flex-start', gap: 12 }}>
                <span className="stat-icon" style={{ flex: '0 0 46px', width: 46, height: 46 }}>
                  <Icon name="box" size={22} />
                </span>
                <div style={{ flex: 1, minWidth: 0 }}>
                  <h3 style={{ color: '#fff', fontSize: 16, fontWeight: 600 }}>{app.displayName}</h3>
                  <p className="cell-mono" style={{ marginTop: 4, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>
                    {app.executablePath}
                  </p>
                  {app.commandLine && (
                    <p className="cell-muted" style={{ fontSize: 12, marginTop: 3 }}>{app.commandLine}</p>
                  )}
                  <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap', marginTop: 12 }}>
                    <span className={`badge ${app.isEnabled ? 'badge-success' : ''}`}>
                      {app.isEnabled ? '已启用' : '已禁用'}
                    </span>
                    <span className="badge">活跃 {app.activeSessionCount} 会话</span>
                  </div>
                  <div className="actions" style={{ marginTop: 16, flexWrap: 'wrap' }}>
                    <button
                      className="btn btn-success btn-sm"
                      onClick={() => { setLaunchApp(app); setLaunchError(''); }}
                      disabled={!app.isEnabled}
                    >
                      启动
                    </button>
                    {isAdmin && (
                      <>
                        <button className="link-btn warning" onClick={() => toggleMutation.mutate(app.id)}>
                          {app.isEnabled ? '禁用' : '启用'}
                        </button>
                        <button className="link-btn" onClick={() => openEdit(app)}>编辑</button>
                        <button
                          className="link-btn danger"
                          onClick={() => confirm({
                            title: '删除应用',
                            message: `确定删除应用「${app.displayName}」？此操作不可撤销。`,
                            confirmText: '删除',
                            danger: true,
                          }).then(ok => { if (ok) deleteMutation.mutate(app.id); })}
                        >
                          删除
                        </button>
                      </>
                    )}
                  </div>
                </div>
              </div>
            </div>
          ))}
        </div>
      )}

      {/* 启动应用弹窗 */}
      {launchApp && (
        <div className="modal-overlay" onClick={() => setLaunchApp(null)}>
          <div className="modal" onClick={e => e.stopPropagation()} role="dialog" aria-modal="true">
            <h3 className="modal-title">启动 {launchApp.displayName}</h3>
            <p className="modal-desc">请输入 RDS 服务器凭据以启动远程应用</p>
            <div className="form-stack">
              <input
                className="input"
                value={launchUsername}
                onChange={e => setLaunchUsername(e.target.value)}
                placeholder="RDS 用户名"
                onKeyDown={e => e.key === 'Enter' && handleLaunch()}
              />
              <input
                className="input"
                type="password"
                value={launchPassword}
                onChange={e => setLaunchPassword(e.target.value)}
                placeholder="RDS 密码"
                onKeyDown={e => e.key === 'Enter' && handleLaunch()}
              />
              {launchError && <div className="auth-error" role="alert">{launchError}</div>}
            </div>
            <div className="modal-footer">
              <button className="btn btn-ghost" onClick={() => setLaunchApp(null)}>
                <CloseIcon />
                取消
              </button>
              <button className="btn btn-success" onClick={handleLaunch} disabled={launchMutation.isPending}>
                {launchMutation.isPending ? <span className="spinner" /> : <Icon name="remoteApp" />}
                启动
              </button>
            </div>
          </div>
        </div>
      )}

      {/* 发布/编辑弹窗：仅管理员可触达 */}
      {isAdmin && showModal && (
        <div className="modal-overlay" onClick={() => setShowModal(false)}>
          <div className="modal modal-lg" onClick={e => e.stopPropagation()} role="dialog" aria-modal="true">
            <h3 className="modal-title">{editingId ? '编辑应用' : '发布应用'}</h3>
            <p className="modal-desc">配置应用的显示名称与可执行文件路径</p>
            <div className="form-stack">
              <div className="field">
                <label className="label">应用名（内部标识）</label>
                <input className="input" value={form.name}
                  onChange={e => setForm({ ...form, name: e.target.value })}
                  placeholder="例如: notepad" disabled={!!editingId} />
              </div>
              <div className="field">
                <label className="label">显示名称</label>
                <input className="input" value={form.displayName}
                  onChange={e => setForm({ ...form, displayName: e.target.value })}
                  placeholder="例如: 记事本" />
              </div>
              <div className="field">
                <label className="label">可执行文件路径</label>
                <input className="input" value={form.executablePath}
                  onChange={e => setForm({ ...form, executablePath: e.target.value })}
                  placeholder="例如: C:\\Windows\\System32\\notepad.exe" />
              </div>
              <div className="form-grid">
                <div className="field">
                  <label className="label">命令行参数（可选）</label>
                  <input className="input" value={form.commandLine}
                    onChange={e => setForm({ ...form, commandLine: e.target.value })}
                    placeholder="例如: /max" />
                </div>
                <div className="field">
                  <label className="label">图标路径（可选）</label>
                  <input className="input" value={form.iconPath}
                    onChange={e => setForm({ ...form, iconPath: e.target.value })}
                    placeholder="例如: notepad.exe,0" />
                </div>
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
                {editingId ? '保存' : '发布'}
              </button>
            </div>
          </div>
        </div>
      )}
      {dialog}
    </div>
  );
}
