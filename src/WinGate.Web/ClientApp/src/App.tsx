import { lazy, Suspense } from 'react';
import { BrowserRouter, Routes, Route, Navigate } from 'react-router-dom';
import Layout from './components/Layout';
import ProtectedRoute from './components/ProtectedRoute';
import RouteErrorBoundary from './components/RouteErrorBoundary';
import { AuthFallback } from './components/RouteFallback';
import {
  loadLogin, loadVerifyTwoFactor,
  loadDashboard, loadServers, loadApps, loadProfile,
  loadRemoteDesktop, loadRemoteApp,
  loadUsers, loadAuditLog, loadSecurity, loadFarms, loadSystemHealth,
} from './routes/loaders';

// 与侧栏预取共用同一批 loader，保证预取的模块就是即将渲染的模块。
const Login = lazy(loadLogin);
const VerifyTwoFactor = lazy(loadVerifyTwoFactor);

const Dashboard = lazy(loadDashboard);
const Servers = lazy(loadServers);
const Apps = lazy(loadApps);
const Profile = lazy(loadProfile);

const RemoteDesktop = lazy(loadRemoteDesktop);
const RemoteApp = lazy(loadRemoteApp);

const Users = lazy(loadUsers);
const AuditLog = lazy(loadAuditLog);
const Security = lazy(loadSecurity);
const Farms = lazy(loadFarms);
const SystemHealth = lazy(loadSystemHealth);

function App() {
  return (
    <BrowserRouter>
      <RouteErrorBoundary>
        <Suspense fallback={<AuthFallback />}>
          <Routes>
            <Route path="/login" element={<Login />} />
            <Route path="/verify-2fa" element={<VerifyTwoFactor />} />

            {/* Protected routes with sidebar layout */}
            <Route element={
              <ProtectedRoute>
                <Layout />
              </ProtectedRoute>
            }>
              {/* Layout 内部还有一层 Suspense：切页时侧栏保持不动，仅内容区显示骨架 */}
              <Route path="/dashboard" element={<Dashboard />} />
              <Route path="/remote" element={<RemoteDesktop />} />
              <Route path="/remote-app" element={<RemoteApp />} />
              <Route path="/servers" element={<Servers />} />
              <Route path="/apps" element={<Apps />} />
              <Route path="/profile" element={<Profile />} />
              <Route path="/users" element={
                <ProtectedRoute requiredRole="Admin">
                  <Users />
                </ProtectedRoute>
              } />
              <Route path="/audit" element={
                <ProtectedRoute requiredRole="Admin">
                  <AuditLog />
                </ProtectedRoute>
              } />
              <Route path="/security" element={
                <ProtectedRoute requiredRole="Admin">
                  <Security />
                </ProtectedRoute>
              } />
              <Route path="/farms" element={
                <ProtectedRoute requiredRole="Admin">
                  <Farms />
                </ProtectedRoute>
              } />
              <Route path="/health" element={
                <ProtectedRoute requiredRole="Admin">
                  <SystemHealth />
                </ProtectedRoute>
              } />
            </Route>

            <Route path="/" element={<Navigate to="/dashboard" replace />} />
            <Route path="*" element={<Navigate to="/dashboard" replace />} />
          </Routes>
        </Suspense>
      </RouteErrorBoundary>
    </BrowserRouter>
  );
}

export default App;
