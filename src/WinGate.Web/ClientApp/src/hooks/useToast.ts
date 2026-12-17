import { useCallback, useEffect, useRef, useState } from 'react';

/**
 * 统一管理页面级提示。
 * 修复旧代码每次 showMsg 都新建 setTimeout、旧 timer 提前清掉新提示的竞态。
 */
export function useToast(duration = 3000) {
  const [message, setMessage] = useState('');
  const [isError, setIsError] = useState(false);
  const timerRef = useRef<number | null>(null);

  const showMsg = useCallback((msg: string, error = false) => {
    if (timerRef.current !== null) window.clearTimeout(timerRef.current);
    setMessage(msg);
    setIsError(error);
    timerRef.current = window.setTimeout(() => {
      setMessage('');
      timerRef.current = null;
    }, duration);
  }, [duration]);

  useEffect(() => () => {
    if (timerRef.current !== null) window.clearTimeout(timerRef.current);
  }, []);

  return { message, isError, showMsg };
}

/** 从 axios 错误中提取后端 message / error，供 mutation onError 统一使用。 */
export function apiError(err: unknown, fallback: string): string {
  const e = err as { response?: { data?: { message?: string; error?: string } } };
  return e?.response?.data?.message || e?.response?.data?.error || fallback;
}
