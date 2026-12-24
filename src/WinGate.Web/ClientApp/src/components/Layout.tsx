import { useState, useEffect, Suspense } from 'react';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { NavLink, Outlet, useNavigate, useLocation } from 'react-router-dom';
import RouteFallback from './RouteFallback';
import { prefetchRoute } from '../routes/prefetch';
import { api } from '../api/client';
import { qk } from '../api/queryKeys';
import { useCurrentUser } from '../hooks/useCurrentUser';
import {
  Icon,
  type IconName,
  LogoutIcon,
  MenuIcon,
  CloseIcon,
  BellIcon,
} from './Icons';

interface NavItem {
  to: string;
  label: string;
  icon: IconName;
}

interface NotificationItem {
  id: string;
  event: string;
  details: string;
  isSuccessful: boolean;
  timestamp: string;
}

const notificationLabel: Record<string, string> = {
  'User.Login': '登录成功',
  'User.2FaVerify': '双因子验证',
  'User.PasswordChange': '密码已修改',
  'User.RoleChange': '角色变更',
  'Session.End': '会话已结束',
};

const formatNotificationTime = (iso: string) => {
  const d = new Date(iso);
  return Number.isNaN(d.getTime()) ? iso : d.toLocaleString('zh-CN', {
    month: '2-digit', day: '2-digit', hour: '2-digit', minute: '2-digit'
  });
};

const userNavItems: NavItem[] = [
  { to: '/dashboard', label: '仪表盘', icon: 'dashboard' },
  { to: '/remote', label: '远程桌面', icon: 'desktop' },
  { to: '/remote-app', label: '远程应用', icon: 'remoteApp' },
  { to: '/apps', label: '应用管理', icon: 'apps' },
  { to: '/servers', label: '服务器管理', icon: 'servers' },
  { to: '/profile', label: '个人设置', icon: 'profile' },
];

const adminNavItems: NavItem[] = [
  { to: '/users', label: '用户管理', icon: 'users' },
  { to: '/audit', label: '审计日志', icon: 'audit' },
  { to: '/farms', label: '服务器农场', icon: 'farms' },
  { to: '/security', label: '安全防护', icon: 'security' },
  { to: '/health', label: '系统健康', icon: 'activity' },
];

const pageTitles: Record<string, string> = {
  '/dashboard': '仪表盘',
  '/remote': '远程桌面',
  '/remote-app': '远程应用',
  '/servers': '服务器管理',
  '/apps': '应用管理',
  '/profile': '个人设置',
  '/users': '用户管理',
  '/audit': '审计日志',
  '/farms': '服务器农场',
  '/security': '安全防护',
  '/health': '系统健康',
};

function Brand() {
  return (
    <div className="sidebar-brand">
      <span className="brand-mark">
        <svg viewBox="0 0 24 24" fill="none" stroke="#fff" strokeWidth="2.2" strokeLinecap="round" strokeLinejoin="round">
          <path d="M3 7.5 12 3l9 4.5-9 4.5-9-4.5Z" />
          <path d="M3 12l9 4.5 9-4.5" />
          <path d="M3 16.5 12 21l9-4.5" />
        </svg>
      </span>
      <div>
        <div className="brand-name">WinGate</div>
        <div className="brand-sub">REMOTE WORKSPACE</div>
      </div>
    </div>
  );
}

function NavSection({
  label,
  items,
  onNavigate,
}: {
  label: string;
  items: NavItem[];
  onNavigate: () => void;
}) {
  return (
    <>
      <div className="nav-section-label">{label}</div>
      {items.map(item => (
        <NavLink
          key={item.to}
          to={item.to}
          onClick={onNavigate}
          onMouseEnter={() => prefetchRoute(item.to)}
          onFocus={() => prefetchRoute(item.to)}
          className={({ isActive }) => `nav-item${isActive ? ' active' : ''}`}
        >
          <Icon name={item.icon} />
          {item.label}
        </NavLink>
      ))}
    </>
  );
}

export default function Layout() {
  const navigate = useNavigate();
  const location = useLocation();
  const queryClient = useQueryClient();
  const { user, isAdmin } = useCurrentUser();
  const [sidebarOpen, setSidebarOpen] = useState(false);
  const [showNotifications, setShowNotifications] = useState(false);

  // 最近活动通知：打开面板时才拉取，减少首屏请求
  const { data: notifications, isLoading: notificationsLoading } = useQuery({
    queryKey: qk.notifications,
    queryFn: () => api.get<{ items: NotificationItem[] }>('/notifications', { params: { count: 5 } })
      .then(r => r.data.items),
    enabled: showNotifications,
    staleTime: 30_000,
  });

  // 路由变化时自动关闭移动端侧栏与通知面板
  useEffect(() => {
    setSidebarOpen(false);
    setShowNotifications(false);
  }, [location.pathname]);

  const handleLogout = () => {
    localStorage.removeItem('token');
    localStorage.removeItem('user');
    queryClient.clear();
    navigate('/login', { replace: true });
  };

  const currentTitle = pageTitles[location.pathname] ?? '控制台';
  const initial = (user.username || 'U').charAt(0).toUpperCase();

  return (
    <div className="app-shell">
      {sidebarOpen && (
        <div className="sidebar-overlay" onClick={() => setSidebarOpen(false)} />
      )}

      <aside className={`sidebar${sidebarOpen ? ' open' : ''}`}>
        <Brand />
        <nav className="sidebar-nav">
          <NavSection label="工作台" items={userNavItems} onNavigate={() => setSidebarOpen(false)} />
          {isAdmin && (
            <NavSection label="系统管理" items={adminNavItems} onNavigate={() => setSidebarOpen(false)} />
          )}
        </nav>
        <div className="sidebar-footer">
          <div className="user-card">
            <span className="avatar">{initial}</span>
            <div className="user-meta">
              <div className="user-name" title={user.username}>{user.username || '用户'}</div>
              <div className="user-role">{isAdmin ? '管理员' : '普通用户'}</div>
            </div>
            <button
              className="icon-btn"
              onClick={handleLogout}
              title="退出登录"
              aria-label="退出登录"
            >
              <LogoutIcon />
            </button>
          </div>
          <button className="btn btn-ghost" style={{ width: '100%' }} onClick={handleLogout}>
            <LogoutIcon />
            退出登录
          </button>
        </div>
      </aside>

      <div className="main-area">
        <header className="topbar">
          <div className="topbar-left">
            <button
              className="icon-btn menu-toggle"
              onClick={() => setSidebarOpen(v => !v)}
              aria-label="打开菜单"
            >
              {sidebarOpen ? <CloseIcon /> : <MenuIcon />}
            </button>
            <div className="breadcrumb">
              <span>WinGate</span>
              <span>/</span>
              <strong>{currentTitle}</strong>
            </div>
          </div>
          <div className="topbar-right">
            <div className="notification-wrap">
              <button
                className="icon-btn"
                title="通知"
                aria-label="通知"
                aria-expanded={showNotifications}
                onClick={() => setShowNotifications(v => !v)}
              >
                <BellIcon />
              </button>
              {showNotifications && (
                <div className="notification-popover" role="region" aria-label="通知列表">
                  <div className="notification-title">最近活动</div>
                  {notificationsLoading && (
                    <div className="notification-empty"><span className="spinner" />加载中...</div>
                  )}
                  {!notificationsLoading && (!notifications || notifications.length === 0) && (
                    <div className="notification-empty">
                      暂无新通知
                      <span>登录、会话等事件将显示在这里</span>
                    </div>
                  )}
                  {!notificationsLoading && notifications && notifications.length > 0 && (
                    <div className="notification-list">
                      {notifications.map(n => (
                        <div className="notification-item" key={n.id}>
                          <span className={`notification-dot ${n.isSuccessful ? 'ok' : 'fail'}`} />
                          <div className="notification-body">
                            <div className="notification-event">
                              {notificationLabel[n.event] ?? n.event}
                            </div>
                            <div className="notification-detail">{n.details}</div>
                            <div className="notification-time">{formatNotificationTime(n.timestamp)}</div>
                          </div>
                        </div>
                      ))}
                    </div>
                  )}
                </div>
              )}
            </div>
            <span className="badge badge-purple">{isAdmin ? 'Admin' : 'User'}</span>
          </div>
        </header>

        <main style={{ flex: 1, minHeight: 0 }}>
          {/* 局部 Suspense：切换路由时侧栏/顶栏不卸载，只替换内容区 */}
          <Suspense fallback={<RouteFallback />}>
            <Outlet />
          </Suspense>
        </main>
      </div>
    </div>
  );
}
