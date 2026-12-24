/**
 * 统一的 React Query 缓存键工厂。
 *
 * 所有 queryKey / invalidateQueries 必须走这里，避免：
 * - 字符串拼写漂移导致失效漏网（改了数据但页面不刷新）
 * - 无法一眼看出某个 key 被哪些页面共享
 */
export const qk = {
  sessions: ['sessions'] as const,
  servers: ['servers'] as const,
  apps: ['apps'] as const,
  users: ['users'] as const,
  farms: ['farms'] as const,
  blacklist: ['blacklist'] as const,
  auditEventTypes: ['auditEventTypes'] as const,
  audit: (page: number, eventType: string) =>
    ['audit', { page, eventType }] as const,
  notifications: ['notifications'] as const,
  currentUser: ['currentUser'] as const,
  allSessions: ['sessions', 'all'] as const,
  sessionHistory: ['sessions', 'history'] as const,
  health: ['health'] as const,
} as const;
