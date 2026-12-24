import {
  loadDashboard, loadServers, loadApps, loadProfile,
  loadRemoteDesktop, loadRemoteApp,
  loadUsers, loadAuditLog, loadSecurity, loadFarms, loadSystemHealth,
} from './loaders';

const routeLoaders: Record<string, () => Promise<unknown>> = {
  '/dashboard': loadDashboard,
  '/servers': loadServers,
  '/apps': loadApps,
  '/profile': loadProfile,
  '/remote': loadRemoteDesktop,
  '/remote-app': loadRemoteApp,
  '/users': loadUsers,
  '/audit': loadAuditLog,
  '/security': loadSecurity,
  '/farms': loadFarms,
  '/health': loadSystemHealth,
};

const done = new Set<string>();
const failed = new Set<string>();

/**
 * 预取目标路由的 chunk。hover/focus 时调用，点击时模块已在内存，消除懒加载等待。
 * 失败不重试（避免网络异常时反复请求），下次导航会走正常的 lazy 加载路径。
 */
export function prefetchRoute(path: string): void {
  if (done.has(path) || failed.has(path)) return;
  const loader = routeLoaders[path];
  if (!loader) return;

  done.add(path);
  void loader().catch(() => {
    done.delete(path);
    failed.add(path);
  });
}
