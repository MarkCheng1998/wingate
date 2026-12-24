import { useQuery } from '@tanstack/react-query';
import { api } from '../api/client';
import { qk } from '../api/queryKeys';

export interface CurrentUser {
  username?: string;
  role?: string;
}

/** token 失效或首屏尚未返回时，localStorage 仅用于展示兜底，不是权限依据。 */
function readLocalUser(): CurrentUser {
  try {
    const parsed: unknown = JSON.parse(localStorage.getItem('user') || '{}');
    if (parsed && typeof parsed === 'object') return parsed as CurrentUser;
  } catch {
    // 用户数据被污染时按「无权限」处理
  }
  return {};
}

/**
 * 当前登录用户。角色以服务端 /api/auth/me 为准（JWT claims），
 * 避免篡改 localStorage 显示管理入口；后端 [Authorize] 仍是最终防线。
 */
export function useCurrentUser(): {
  user: CurrentUser;
  isAdmin: boolean;
  isLoading: boolean;
} {
  const { data } = useQuery({
    queryKey: qk.currentUser,
    queryFn: () => api.get<CurrentUser>('/auth/me').then(r => r.data),
    enabled: !!localStorage.getItem('token'),
    staleTime: 5 * 60_000,
  });

  const user = data ?? readLocalUser();
  return { user, isAdmin: user.role === 'Admin', isLoading: !data };
}
