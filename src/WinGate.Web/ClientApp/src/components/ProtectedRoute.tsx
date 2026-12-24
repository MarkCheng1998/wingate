import { Navigate } from 'react-router-dom';
import { useCurrentUser } from '../hooks/useCurrentUser';

interface Props {
  children: React.ReactNode;
  requiredRole?: string;
}

export default function ProtectedRoute({ children, requiredRole }: Props) {
  const token = localStorage.getItem('token');
  const { isAdmin, isLoading } = useCurrentUser();

  if (!token) {
    return <Navigate to="/login" replace />;
  }

  // 权限以服务端 /auth/me 为准；校验期间不渲染受限页面，避免闪烁。
  if (requiredRole && isLoading) {
    return <div className="loading"><span className="spinner" /> 正在校验权限...</div>;
  }
  if (requiredRole && !isAdmin) {
    return <Navigate to="/dashboard" replace />;
  }

  return <>{children}</>;
}
