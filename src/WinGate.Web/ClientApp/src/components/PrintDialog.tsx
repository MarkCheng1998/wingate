import { useEffect, useState } from 'react';
import { PrinterIcon, CloseIcon } from './Icons';

/**
 * 远程打印通知中心。
 *
 * 旧实现只有 printJobReceived 往 sessionStorage 写、没有任何组件读取，
 * 属于死代码。现在通过浏览器事件把 onPrint 产生的任务推给挂载在会话页的
 * 通知中心，用户能明确看到「打印任务已到达」而不是静默下载。
 */
export interface PrintJob {
  id: string;
  filename: string;
  timestamp: string;
  blobUrl: string;
}

const PRINT_EVENT = 'wingate:print-job';

function readJobs(): PrintJob[] {
  try {
    const parsed = JSON.parse(sessionStorage.getItem('printJobs') || '[]');
    return Array.isArray(parsed) ? parsed.slice(-10) : [];
  } catch {
    return [];
  }
}

export function printJobReceived(filename: string, blobUrl: string): void {
  const job: PrintJob = {
    id: `${Date.now()}-${Math.random().toString(36).slice(2, 8)}`,
    filename,
    timestamp: new Date().toISOString(),
    blobUrl,
  };
  try {
    sessionStorage.setItem('printJobs', JSON.stringify([...readJobs(), job].slice(-10)));
  } catch { /* 隐私模式下 sessionStorage 可能不可用，不影响通知本身 */ }
  window.dispatchEvent(new CustomEvent<PrintJob>(PRINT_EVENT, { detail: job }));
}

export function PrintNotificationCenter() {
  const [jobs, setJobs] = useState<PrintJob[]>(readJobs);
  const [dismissed, setDismissed] = useState<string[]>([]);

  useEffect(() => {
    const onJob = (event: Event) => {
      const job = (event as CustomEvent<PrintJob>).detail;
      setJobs(prev => [...prev, job].slice(-10));
    };
    window.addEventListener(PRINT_EVENT, onJob);
    return () => window.removeEventListener(PRINT_EVENT, onJob);
  }, []);

  const visible = jobs.filter(j => !dismissed.includes(j.id)).slice(-3).reverse();
  if (visible.length === 0) return null;

  return (
    <div className="print-toast-list" role="status" aria-live="polite">
      {visible.map(job => (
        <div className="print-toast" key={job.id}>
          <span className="print-toast-icon"><PrinterIcon /></span>
          <div className="print-toast-body">
            <div className="print-toast-title">远程打印任务已到达</div>
            <div className="print-toast-desc">
              {job.filename} · {new Date(job.timestamp).toLocaleTimeString('zh-CN')}
            </div>
          </div>
          <button
            className="icon-btn"
            title="忽略"
            onClick={() => setDismissed(prev => [...prev, job.id])}
          >
            <CloseIcon />
          </button>
        </div>
      ))}
    </div>
  );
}
