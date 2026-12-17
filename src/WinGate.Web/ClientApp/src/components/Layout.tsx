import { useState, useEffect, Suspense } from 'react';
import { NavLink, Outlet, useNavigate, useLocation } from 'react-router-dom';
import RouteFallback from './RouteFallback';
import { prefetchRoute } from '../routes/prefetch';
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
};

function readUser(): { username?: string; role?: string } {
  try {
    return JSON.parse(localStorage.getItem('user') || '{}');
  } catch {
    return {};
  }
}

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
  const user = readUser();
  const isAdmin = user.role === 'Admin';
  const [sidebarOpen, setSidebarOpen] = useState(false);
  const [showNotifications, setShowNotifications] = useState(false);

  // 路由变化时自动关闭移动端侧栏与通知面板
  useEffect(() => {
    setSidebarOpen(false);
    setShowNotifications(false);
  }, [location.pathname]);

  const handleLogout = () => {
    localStorage.removeItem('token');
    localStorage.removeItem('user');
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
                  <div className="notification-title">通知</div>
                  <div className="notification-empty">
                    暂无新通知
                    <span>系统事件将显示在这里</span>
                  </div>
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
