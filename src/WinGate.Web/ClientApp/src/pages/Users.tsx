import { useQuery, useMutation, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { api } from '../api/client';
import { qk } from '../api/queryKeys';
import { useToast, apiError } from '../hooks/useToast';
import { useConfirm } from '../components/ConfirmDialog';
import { Icon, CheckIcon, CloseIcon, UsersIcon, KeyIcon } from '../components/Icons';

interface User {
  id: string;
  username: string;
  email: string;
  role: string;
  isActive: boolean;
  createdAt: string;
  lastLoginAt: string | null;
  maxSessions: number;
}

export default function Users() {
  const queryClient = useQueryClient();
  const [editingId, setEditingId] = useState<string | null>(null);
  const [newPassword, setNewPassword] = useState('');
  const [maxDrafts, setMaxDrafts] = useState<Record<string, number>>({});
  const { message, isError, showMsg } = useToast();
  const { confirm, dialog } = useConfirm();

  const currentUsername = (() => {
    try { return JSON.parse(localStorage.getItem('user') || '{}').username as string | undefined; }
    catch { return undefined; }
  })();

  const { data: users, isLoading } = useQuery({
    queryKey: qk.users,
    queryFn: () => api.get<User[]>('/users').then(r => r.data),
    refetchInterval: 30000,
  });

  const setRole = useMutation({
    mutationFn: ({ id, role }: { id: string; role: string }) =>
      api.put(`/users/${id}/role`, { role }),
    onSuccess: () => { queryClient.invalidateQueries({ queryKey: qk.users }); showMsg('角色已更新'); },
    onError: (err) => showMsg(apiError(err, '角色更新失败'), true),
  });

  const toggleActive = useMutation({
    mutationFn: ({ id, isActive }: { id: string; isActive: boolean }) =>
      api.put(`/users/${id}/active`, { isActive }),
    onSuccess: () => { queryClient.invalidateQueries({ queryKey: qk.users }); showMsg('状态已更新'); },
    onError: (err) => showMsg(apiError(err, '状态更新失败'), true),
  });

  const setMaxSessions = useMutation({
    mutationFn: ({ id, maxSessions }: { id: string; maxSessions: number }) =>
      api.put(`/users/${id}/max-sessions`, { maxSessions }),
    onSuccess: () => { queryClient.invalidateQueries({ queryKey: qk.users }); showMsg('会话上限已更新'); },
    onError: (err) => showMsg(apiError(err, '会话上限更新失败'), true),
  });

  const resetPassword = useMutation({
    mutationFn: ({ id, newPassword }: { id: string; newPassword: string }) =>
      api.post(`/users/${id}/reset-password`, { newPassword }),
    onSuccess: () => { setEditingId(null); setNewPassword(''); showMsg('密码已重置'); },
    onError: (err) => showMsg(apiError(err, '密码重置失败'), true),
  });

  const deleteUser = useMutation({
    mutationFn: (id: string) => api.delete(`/users/${id}`),
    onSuccess: () => { queryClient.invalidateQueries({ queryKey: qk.users }); showMsg('用户已删除'); },
    onError: (err) => showMsg(apiError(err, '删除失败'), true),
  });

  const isSelf = (u: User) => !!currentUsername && u.username === currentUsername;


  return (
    <div className="page">
      <div className="page-header">
        <div>
          <h1 className="page-title">用户管理</h1>
          <p className="page-subtitle">管理系统用户、角色与访问权限</p>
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
      ) : !users?.length ? (
        <div className="card empty-state">
          <div className="empty-icon"><UsersIcon /></div>
          <div className="empty-title">暂无用户</div>
          <div className="empty-desc">系统中还没有注册用户</div>
        </div>
      ) : (
        <div className="table-wrap">
          <div className="table-scroll">
            <table className="data-table">
              <thead>
                <tr>
                  <th>用户</th>
                  <th>邮箱</th>
                  <th>角色</th>
                  <th>状态</th>
                  <th>最大会话</th>
                  <th>最后登录</th>
                  <th style={{ textAlign: 'right' }}>操作</th>
                </tr>
              </thead>
              <tbody>
                {users.map(u => (
                  <tr key={u.id}>
                    <td>
                      <div style={{ display: 'flex', alignItems: 'center', gap: 10 }}>
                        <span className="avatar" style={{ width: 30, height: 30, flex: '0 0 30px', fontSize: 12 }}>
                          {(u.username || 'U').charAt(0).toUpperCase()}
                        </span>
                        <span className="cell-strong">{u.username}</span>
                      </div>
                    </td>
                    <td>{u.email}</td>
                    <td>
                      <select
                        className="input"
                        style={{ width: 'auto', padding: '5px 10px', fontSize: 12 }}
                        value={u.role}
                        disabled={isSelf(u)}
                        title={isSelf(u) ? '不能修改自己的角色' : undefined}
                        onChange={e => setRole.mutate({ id: u.id, role: e.target.value })}
                      >
                        <option value="User">User</option>
                        <option value="Admin">Admin</option>
                      </select>
                    </td>
                    <td>
                      <button
                        className={`badge ${u.isActive ? 'badge-success' : 'badge-danger'}`}
                        style={{ border: 'none', cursor: isSelf(u) ? 'not-allowed' : 'pointer' }}
                        disabled={isSelf(u)}
                        title={isSelf(u) ? '不能停用自己' : undefined}
                        onClick={() => toggleActive.mutate({ id: u.id, isActive: !u.isActive })}
                      >
                        <span className="status-dot" />
                        {u.isActive ? '启用' : '禁用'}
                      </button>
                    </td>
                    <td>
                      <input
                        className="input"
                        type="number"
                        min={1}
                        max={20}
                        style={{ width: 70, padding: '5px 8px', fontSize: 12 }}
                        value={maxDrafts[u.id] ?? u.maxSessions}
                        disabled={isSelf(u)}
                        title={isSelf(u) ? '不能修改自己的会话上限' : '失焦后保存，范围 1-20'}
                        onChange={e => setMaxDrafts(d => ({ ...d, [u.id]: Number(e.target.value) }))}
                        onBlur={() => {
                          const value = maxDrafts[u.id];
                          if (value === undefined || value === u.maxSessions) return;
                          if (!Number.isInteger(value) || value < 1 || value > 20) {
                            showMsg('会话上限需为 1-20 的整数', true);
                            setMaxDrafts(d => { const next = { ...d }; delete next[u.id]; return next; });
                            return;
                          }
                          setMaxSessions.mutate({ id: u.id, maxSessions: value });
                        }}
                      />
                    </td>
                    <td className="cell-muted">
                      {u.lastLoginAt ? new Date(u.lastLoginAt).toLocaleString() : '从未登录'}
                    </td>
                    <td>
                      <div className="actions" style={{ justifyContent: 'flex-end' }}>
                        {editingId === u.id ? (
                          <>
                            <input
                              className="input"
                              style={{ width: 120, padding: '5px 8px', fontSize: 12 }}
                              type="password"
                              placeholder="新密码"
                              value={newPassword}
                              onChange={e => setNewPassword(e.target.value)}
                            />
                            <button
                              className="icon-btn"
                              title="确认"
                              onClick={() => {
                                if (newPassword.length < 8) {
                                  showMsg('新密码至少 8 位', true);
                                  return;
                                }
                                resetPassword.mutate({ id: u.id, newPassword });
                              }}
                            >
                              <CheckIcon />
                            </button>
                            <button className="icon-btn" title="取消" onClick={() => setEditingId(null)}>
                              <CloseIcon />
                            </button>
                          </>
                        ) : (
                          <>
                            <button className="link-btn" onClick={() => setEditingId(u.id)}>
                              <KeyIcon style={{ width: 14, height: 14, verticalAlign: '-3px', marginRight: 3 }} />
                              重置密码
                            </button>
                            {!isSelf(u) && (
                              <button
                                className="link-btn danger"
                                onClick={() => confirm({
                                  title: '删除用户',
                                  message: `确定删除用户「${u.username}」？其审计记录将保留，但账户无法恢复。`,
                                  confirmText: '删除',
                                  danger: true,
                                }).then(ok => { if (ok) deleteUser.mutate(u.id); })}
                              >
                                删除
                              </button>
                            )}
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
      {dialog}
    </div>
  );
}
