// Print dialog notification — displayed when a remote print job arrives
// This is integrated inline in RemoteDesktop.tsx via the onprint handler

// For standalone usage or future enhancement, this component provides a print job notification UI
export interface PrintJob {
  id: string;
  filename: string;
  timestamp: Date;
  blobUrl: string;
}

export function printJobReceived(filename: string, blobUrl: string): void {
  // Store print job info for notification
  const jobs: PrintJob[] = JSON.parse(sessionStorage.getItem('printJobs') || '[]');
  jobs.push({
    id: Date.now().toString(),
    filename,
    timestamp: new Date(),
    blobUrl
  });
  sessionStorage.setItem('printJobs', JSON.stringify(jobs.slice(-10))); // Keep last 10
}
