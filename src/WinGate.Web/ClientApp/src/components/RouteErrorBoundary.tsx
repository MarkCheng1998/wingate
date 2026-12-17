import { Component, type ErrorInfo, type ReactNode } from 'react';

interface Props {
  children: ReactNode;
}

interface State {
  error: Error | null;
}

export interface ErrorReport {
  kind: 'chunk' | 'render';
  message: string;
  stack?: string;
  componentStack?: string;
  route: string;
  at: string;
  ua: string;
}

declare global {
  interface Window {
    /** 注入自定义上报通道（如 Sentry / 自建日志服务）；未注入时降级为 console。 */
    __WG_ERROR_REPORT__?: (report: ErrorReport) => void;
  }
}

const recent = new Map<string, number>();
const DEDUPE_MS = 5000;

function report(error: Error, info: ErrorInfo): void {
  const kind: ErrorReport['kind'] = /chunk|module|dynamically imported|loading/i.test(error.message)
    ? 'chunk'
    : 'render';
  const key = `${kind}:${error.message}`;
  const now = Date.now();
  if (now - (recent.get(key) ?? 0) < DEDUPE_MS) return;
  recent.set(key, now);

  const payload: ErrorReport = {
    kind,
    message: error.message,
    stack: error.stack,
    componentStack: info.componentStack || undefined,
    route: window.location.pathname,
    at: new Date().toISOString(),
    ua: navigator.userAgent,
  };

  if (typeof window.__WG_ERROR_REPORT__ === 'function') {
    try {
      window.__WG_ERROR_REPORT__(payload);
      return;
    } catch {
      // 上报通道自身异常不能影响错误界面展示
    }
  }
  console.error('[RouteErrorBoundary]', payload);
}

/**
 * 捕获路由 chunk 加载失败 / 渲染异常，避免整站白屏。
 * 生产环境常见于发版后旧页面仍引用已失效的 chunk 文件名。
 */
export default class RouteErrorBoundary extends Component<Props, State> {
  state: State = { error: null };

  static getDerivedStateFromError(error: Error): State {
    return { error };
  }

  componentDidCatch(error: Error, info: ErrorInfo) {
    report(error, info);
  }

  private retry = () => {
    // 强制刷新可重新拉取 index.html 与新 chunk 清单
    window.location.reload();
  };

  render() {
    if (!this.state.error) return this.props.children;

    const isChunkError = /chunk|module|dynamically imported|loading/i.test(
      this.state.error.message
    );

    return (
      <div className="page">
        <div className="card card-pad route-error">
          <div className="empty-icon">!</div>
          <h2 className="empty-title">
            {isChunkError ? '页面资源加载失败' : '页面出现错误'}
          </h2>
          <p className="empty-desc">
            {isChunkError
              ? '可能是系统刚完成更新，请刷新页面重新加载。'
              : this.state.error.message}
          </p>
          <button className="btn btn-primary" onClick={this.retry}>
            重新加载
          </button>
        </div>
      </div>
    );
  }
}
