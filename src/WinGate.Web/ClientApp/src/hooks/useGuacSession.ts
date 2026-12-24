import { useCallback, useEffect, useRef, useState } from 'react';
import Guacamole from 'guacamole-common-js';
import { printJobReceived } from '../components/PrintDialog';

export interface GuacSessionOptions {
  /** 后端返回的 WebSocket 地址（认证凭据由 hook 统一追加） */
  wsUrl: string;
  /**
   * 短期网关票据（2 分钟、一次性、仅 gateway audience），优先使用。
   * 后端未升级时可省略，此时回退到 localStorage 中的长期 token。
   */
  ticket?: string;
  /** 网关隧道 id，用于管理员强制关闭与服务端会话关联 */
  connectionId?: string;
  /** 服务端建档的会话 id，用于网关心跳与异常断开回调 */
  sessionId?: string;
  /** 后端返回的 Guacamole 连接参数，必须传给 client.connect() */
  parameters: Record<string, unknown>;
  onStatus?: (text: string) => void;
  onError?: (message: string) => void;
  onDisconnected?: () => void;
  onPrint?: (blob: Blob, filename: string) => void;
}

const STATE_LABELS = ['空闲', '连接中', '等待中', '已连接', '断开中', '已断开'];

/**
 * 统一的 Guacamole 会话生命周期管理。
 *
 * 修复点：
 * 1. 旧代码创建 client 后从未调用 connect()，WebSocket 永远不会建立；
 * 2. 旧代码用 setTimeout(100ms) 等 display 容器，但容器在 connected=true
 *    时才渲染，形成「不 connect 就不渲染、不渲染就不 connect」的死锁；
 *    这里改为先让页面挂载容器，再由 effect 挂载 display 并 connect；
 * 3. mouse / touch 事件对象未持有引用，卸载后残留监听器；
 * 4. 远程打印用 StringReader 读 PDF 二进制，会损坏数据，改用 ArrayBufferReader。
 */
export function useGuacSession() {
  const displayRef = useRef<HTMLDivElement>(null);
  const clientRef = useRef<Guacamole.Client | null>(null);
  const keyboardRef = useRef<Guacamole.Keyboard | null>(null);
  const mouseRef = useRef<Guacamole.Mouse | null>(null);
  const touchRef = useRef<Guacamole.Mouse.Touchscreen | null>(null);
  const configRef = useRef<GuacSessionOptions | null>(null);

  // 每次 start 递增，确保 effect 重新执行（StrictMode 下也稳定）
  const [sessionKey, setSessionKey] = useState(0);

  const teardown = useCallback(() => {
    if (keyboardRef.current) {
      keyboardRef.current.onkeydown = null;
      keyboardRef.current.onkeyup = null;
    }
    const client = clientRef.current;
    keyboardRef.current = null;
    mouseRef.current = null;
    touchRef.current = null;
    clientRef.current = null;
    if (client) {
      try { client.disconnect(); } catch { /* 已断开时忽略 */ }
    }
    if (displayRef.current) displayRef.current.replaceChildren();
  }, []);

  const start = useCallback((config: GuacSessionOptions) => {
    teardown();
    configRef.current = config;

    // Prefer the short-lived gateway ticket. Never put the long-lived login
    // token in the URL when a ticket is available — URLs get logged by proxies.
    const authParam = config.ticket
      ? { key: 'ticket', value: config.ticket }
      : { key: 'token', value: localStorage.getItem('token') || '' };
    const separator = config.wsUrl.includes('?') ? '&' : '?';
    const extra = [
      config.connectionId ? `connectionId=${encodeURIComponent(config.connectionId)}` : '',
      config.sessionId ? `sessionId=${encodeURIComponent(config.sessionId)}` : '',
    ].filter(Boolean).join('&');
    const wsUrl = `${config.wsUrl}${separator}${authParam.key}=${encodeURIComponent(authParam.value)}`
      + (extra ? `&${extra}` : '');
    const tunnel = new Guacamole.WebSocketTunnel(wsUrl);
    const client = new Guacamole.Client(tunnel);
    clientRef.current = client;

    client.onstatechange = (state) => {
      config.onStatus?.(STATE_LABELS[state] ?? `状态: ${state}`);
      if (state === Guacamole.Client.State.DISCONNECTED) config.onDisconnected?.();
    };

    client.onerror = (status: Guacamole.Status) => {
      config.onError?.(`连接错误 (${status.code}): ${status.message}`);
      teardown();
    };

    client.onname = (name: string) => config.onStatus?.(`已连接到 ${name}`);

    // onprint 是 Guacamole 运行时事件，@types 未声明
    (client as any).onprint = (
      stream: Guacamole.OutputStream,
      mimetype: string,
      filename: string
    ) => {
      const reader = new Guacamole.ArrayBufferReader(stream as any);
      const chunks: ArrayBuffer[] = [];
      reader.ondata = (chunk: ArrayBuffer) => chunks.push(chunk);
      reader.onend = () => {
        const blob = new Blob(chunks, { type: mimetype || 'application/pdf' });
        const name = filename || 'print-output.pdf';
        // P1-1：无论页面是否绑定 onPrint，都先记录通知，消除静默下载。
        printJobReceived(name, URL.createObjectURL(blob));
        config.onPrint?.(blob, name);
      };
    };

    setSessionKey(k => k + 1);
  }, [teardown]);

  // 容器挂载后才绑定输入设备并真正发起连接
  useEffect(() => {
    if (sessionKey === 0) return;
    const host = displayRef.current;
    const client = clientRef.current;
    const config = configRef.current;
    if (!host || !client || !config) return;

    const displayElement = client.getDisplay().getElement();
    host.replaceChildren(displayElement);

    const keyboard = new Guacamole.Keyboard(displayElement);
    keyboard.onkeydown = (keysym: number) => client.sendKeyEvent(1, keysym);
    keyboard.onkeyup = (keysym: number) => client.sendKeyEvent(0, keysym);
    keyboardRef.current = keyboard;

    const mouse = new Guacamole.Mouse(displayElement);
    mouse.onEach(['mousedown', 'mousemove', 'mouseup'], (e: any) => {
      client.sendMouseState(e.state, true);
    });
    mouse.on('mouseout', () => client.getDisplay().showCursor(false));
    mouseRef.current = mouse;

    const touch = new Guacamole.Mouse.Touchscreen(displayElement);
    touch.onEach(['mousedown', 'mousemove', 'mouseup'], (e: any) => {
      client.getDisplay().showCursor(true);
      client.sendMouseState(e.state, true);
    });
    touchRef.current = touch;

    // 关键：显式 connect，传入后端 parameters（旧代码缺失此调用）
    try {
      client.connect(config.parameters);
    } catch (err: any) {
      config.onError?.(err?.message || '建立 Guacamole 连接失败');
      teardown();
    }
  }, [sessionKey, teardown]);

  useEffect(() => () => teardown(), [teardown]);

  return { displayRef, start, stop: teardown, clientRef };
}

/** 下载远程打印产生的文件（PDF 等）。 */
export function downloadPrintJob(blob: Blob, filename: string) {
  const url = URL.createObjectURL(blob);
  const a = document.createElement('a');
  a.href = url;
  a.download = filename;
  document.body.appendChild(a);
  a.click();
  document.body.removeChild(a);
  // 延迟释放，避免部分浏览器在 click 尚未消费 blob 时提前失效
  setTimeout(() => URL.revokeObjectURL(url), 1000);
}
