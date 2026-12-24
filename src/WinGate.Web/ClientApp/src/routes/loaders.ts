/**
 * 路由 chunk 的唯一加载入口。
 * App 的 React.lazy 与侧栏预取共用这些函数，确保预取的正是要渲染的模块。
 */
export const loadLogin = () => import('../pages/Login');
export const loadVerifyTwoFactor = () => import('../pages/VerifyTwoFactor');

export const loadDashboard = () => import('../pages/Dashboard');
export const loadServers = () => import('../pages/Servers');
export const loadApps = () => import('../pages/Apps');
export const loadProfile = () => import('../pages/Profile');

export const loadRemoteDesktop = () => import('../pages/RemoteDesktop');
export const loadRemoteApp = () => import('../pages/RemoteApp');

export const loadUsers = () => import('../pages/Users');
export const loadAuditLog = () => import('../pages/AuditLog');
export const loadSecurity = () => import('../pages/Security');
export const loadFarms = () => import('../pages/Farms');
export const loadSystemHealth = () => import('../pages/SystemHealth');
