import { useState, useCallback, type ReactNode } from 'react';

interface ConfirmOptions {
  title?: string;
  message: string;
  confirmText?: string;
  danger?: boolean;
}

type ConfirmFn = (options: ConfirmOptions) => Promise<boolean>;

/**
 * 轻量确认对话框，替代阻塞式 window.confirm。
 * 用法：
 *   const { confirm, dialog } = useConfirm();
 *   <button onClick={() => confirm({ message: '确定删除?' }).then(ok => ok && mutate())}>
 *   {dialog}
 */
export function useConfirm(): { confirm: ConfirmFn; dialog: ReactNode } {
  const [options, setOptions] = useState<ConfirmOptions | null>(null);
  const [resolver, setResolver] = useState<((value: boolean) => void) | null>(null);

  const confirm = useCallback((opts: ConfirmOptions) => {
    return new Promise<boolean>(resolve => {
      setOptions(opts);
      setResolver(() => resolve);
    });
  }, []);

  const settle = (result: boolean) => {
    resolver?.(result);
    setResolver(null);
    setOptions(null);
  };

  const dialog = options ? (
    <div className="modal-overlay" role="presentation" onClick={() => settle(false)}>
      <div className="modal confirm-card" role="alertdialog" aria-modal="true"
        aria-labelledby="confirm-title" onClick={e => e.stopPropagation()}>
        <h3 id="confirm-title" className="confirm-title">
          {options.title ?? '请确认'}
        </h3>
        <p className="confirm-message">{options.message}</p>
        <div className="confirm-actions">
          <button className="btn btn-ghost" onClick={() => settle(false)}>取消</button>
          <button
            className={`btn ${options.danger ? 'btn-danger' : 'btn-primary'}`}
            onClick={() => settle(true)}
          >
            {options.confirmText ?? '确定'}
          </button>
        </div>
      </div>
    </div>
  ) : null;

  return { confirm, dialog };
}
