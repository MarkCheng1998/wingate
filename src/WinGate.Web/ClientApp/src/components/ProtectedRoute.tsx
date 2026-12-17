import { Navigate } from 'react-router-dom';

interface Props {
  children: React.ReactNode;
  requiredRole?: string;
}

function readUser(): { role?: string } {
  try {
    const raw = localStorage.getItem('user');
    if (!raw) return {};
    const parsed: unknown = JSON.parse(raw);
    if (parsed && typeof parsed === 'object') return parsed as { role?: string };
  } catch {
    // 用户数据被污染时不能让整站白屏，按「无权限」处理
  }
  return {};
}

export default function ProtectedRoute({ children, requiredRole }: Props) {
  const token = localStorage.getItem('token');
  const user = readUser();

  if (!token) {
    return <Navigate to="/login" replace />;
  }

  // requiredRole=Admin 时仅管理员可进入；其他角色要求下管理员同样放行
  if (requiredRole && user.role !== requiredRole && user.role !== 'Admin') {
    return <Navigate to="/dashboard" replace />;
  }

  return <>{children}</>;
}
