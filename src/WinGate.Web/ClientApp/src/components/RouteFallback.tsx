/** 路由级代码分割的加载骨架：保持视觉连续，避免白屏闪烁。 */
export default function RouteFallback() {
  return (
    <div className="page" aria-busy="true" aria-label="页面加载中">
      <div className="route-fallback">
        <div className="route-fallback-head">
          <span className="route-fallback-title shimmer-block" />
          <span className="route-fallback-sub shimmer-block" />
        </div>
        <div className="route-fallback-stats">
          {[0, 1, 2, 3].map(i => (
            <span key={i} className="route-fallback-stat shimmer-block" />
          ))}
        </div>
        <div className="route-fallback-rows">
          {[0, 1, 2, 3, 4].map(i => (
            <span key={i} className="route-fallback-row shimmer-block" />
          ))}
        </div>
      </div>
    </div>
  );
}

/** 认证页专用：居中小卡片，避免整页骨架破坏登录视觉。 */
export function AuthFallback() {
  return (
    <div className="auth-page">
      <section className="auth-visual">
        <div className="auth-visual-inner">
          <div className="auth-logo">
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
        </div>
      </section>
      <section className="auth-panel">
        <div className="auth-card">
          <div className="loading"><span className="spinner" /> 正在加载...</div>
        </div>
      </section>
    </div>
  );
}
