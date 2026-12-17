/**
 * 统一图标组件（Lucide 风格线性图标）
 * 用法：<Icon name="dashboard" /> 或 <DashboardIcon />
 * 全部使用 currentColor，自动继承父级文字色，支持 size 覆盖。
 */
import type { SVGProps } from 'react';

export type IconName =
  | 'dashboard' | 'desktop' | 'apps' | 'servers' | 'profile'
  | 'users' | 'audit' | 'farms' | 'security' | 'remoteApp'
  | 'plus' | 'logout' | 'menu' | 'bell' | 'search' | 'close'
  | 'check' | 'alert' | 'info' | 'clock' | 'key' | 'mail'
  | 'lock' | 'box' | 'printer' | 'wifi' | 'activity' | 'shield'
  | 'chevronLeft' | 'chevronRight' | 'database' | 'heartbeat' | 'edit' | 'trash';

type IconProps = SVGProps<SVGSVGElement> & {
  name?: IconName;
  size?: number;
};

const paths: Record<IconName, React.ReactNode> = {
  dashboard: (
    <>
      <rect x="3" y="3" width="7" height="9" rx="1.5" />
      <rect x="14" y="3" width="7" height="5" rx="1.5" />
      <rect x="14" y="12" width="7" height="9" rx="1.5" />
      <rect x="3" y="16" width="7" height="5" rx="1.5" />
    </>
  ),
  desktop: (
    <>
      <rect x="2" y="3" width="20" height="14" rx="2" />
      <path d="M8 21h8M12 17v4" />
    </>
  ),
  apps: (
    <>
      <rect x="3" y="3" width="7" height="7" rx="1.5" />
      <rect x="14" y="3" width="7" height="7" rx="1.5" />
      <rect x="3" y="14" width="7" height="7" rx="1.5" />
      <rect x="14" y="14" width="7" height="7" rx="1.5" />
    </>
  ),
  servers: (
    <>
      <rect x="3" y="4" width="18" height="7" rx="2" />
      <rect x="3" y="13" width="18" height="7" rx="2" />
      <path d="M7 7.5h.01M7 16.5h.01" />
    </>
  ),
  profile: (
    <>
      <circle cx="12" cy="8" r="4" />
      <path d="M4 21c0-4 3.6-6 8-6s8 2 8 6" />
    </>
  ),
  users: (
    <>
      <circle cx="9" cy="8" r="3.5" />
      <path d="M2.5 20c0-3.6 2.9-5.5 6.5-5.5s6.5 1.9 6.5 5.5" />
      <path d="M16 5.2a3.5 3.5 0 0 1 0 6.6M18 14.8c2.4.7 3.5 2.4 3.5 5.2" />
    </>
  ),
  audit: (
    <>
      <path d="M7 3h10a2 2 0 0 1 2 2v16a2 2 0 0 1-2 2H7a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2Z" />
      <path d="M9 8h6M9 12h6M9 16h4" />
    </>
  ),
  farms: (
    <>
      <path d="M3 21V9l6-4 6 4v12M15 21V12l6 4v5" />
      <path d="M2 21h20M7 12v2M7 16v2M11 12v2M11 16v2" />
    </>
  ),
  security: (
    <>
      <path d="M12 2 4 5v6c0 5 3.4 9.2 8 11 4.6-1.8 8-6 8-11V5l-8-3Z" />
      <path d="m9 12 2 2 4-4" />
    </>
  ),
  remoteApp: (
    <>
      <rect x="2" y="4" width="20" height="14" rx="2" />
      <path d="M8 21h8M12 18v3M10 10l3 2-3 2" />
    </>
  ),
  plus: <path d="M12 5v14M5 12h14" />,
  logout: (
    <>
      <path d="M9 21H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h4" />
      <path d="m16 17 5-5-5-5M21 12H9" />
    </>
  ),
  menu: <path d="M4 6h16M4 12h16M4 18h16" />,
  bell: (
    <>
      <path d="M18 8a6 6 0 0 0-12 0c0 7-3 8-3 9h18c0-1-3-2-3-9" />
      <path d="M10 21h4" />
    </>
  ),
  search: (
    <>
      <circle cx="11" cy="11" r="7" />
      <path d="m20 20-3.5-3.5" />
    </>
  ),
  close: <path d="M18 6 6 18M6 6l12 12" />,
  check: <path d="m5 13 4 4L19 7" />,
  alert: (
    <>
      <path d="M12 3 2 20h20L12 3Z" />
      <path d="M12 9v5M12 17h.01" />
    </>
  ),
  info: (
    <>
      <circle cx="12" cy="12" r="9" />
      <path d="M12 11v5M12 8h.01" />
    </>
  ),
  clock: (
    <>
      <circle cx="12" cy="12" r="9" />
      <path d="M12 7v5l3 2" />
    </>
  ),
  key: (
    <>
      <circle cx="8" cy="15" r="4" />
      <path d="m11 12 8-8M17 6l2 2" />
    </>
  ),
  mail: (
    <>
      <rect x="2" y="4" width="20" height="16" rx="2" />
      <path d="m3 6 9 7 9-7" />
    </>
  ),
  lock: (
    <>
      <rect x="4" y="10" width="16" height="11" rx="2" />
      <path d="M8 10V7a4 4 0 0 1 8 0v3" />
    </>
  ),
  box: (
    <>
      <path d="m12 2 9 5-9 5-9-5 9-5ZM3 7v10l9 5 9-5V7" />
      <path d="M12 12v10" />
    </>
  ),
  printer: (
    <>
      <path d="M6 9V3h12v6M6 18H4a2 2 0 0 1-2-2v-5a2 2 0 0 1 2-2h16a2 2 0 0 1 2 2v5a2 2 0 0 1-2 2h-2" />
      <rect x="6" y="15" width="12" height="6" rx="1" />
    </>
  ),
  wifi: (
    <>
      <path d="M2 8.8a16 16 0 0 1 20 0M5 12.5a11 11 0 0 1 14 0M8.5 16.2a6 6 0 0 1 7 0" />
      <path d="M12 20h.01" />
    </>
  ),
  activity: <path d="M3 12h4l3-8 4 16 3-8h4" />,
  shield: (
    <>
      <path d="M12 2 4 5v6c0 5 3.4 9.2 8 11 4.6-1.8 8-6 8-11V5l-8-3Z" />
    </>
  ),
  chevronLeft: <path d="m15 18-6-6 6-6" />,
  chevronRight: <path d="m9 18 6-6-6-6" />,
  database: (
    <>
      <ellipse cx="12" cy="5" rx="9" ry="3" />
      <path d="M3 5v14c0 1.7 4 3 9 3s9-1.3 9-3V5" />
      <path d="M3 12c0 1.7 4 3 9 3s9-1.3 9-3" />
    </>
  ),
  heartbeat: (
    <>
      <path d="M20.8 5.6a5 5 0 0 0-7.1 0L12 7.3l-1.7-1.7a5 5 0 0 0-7.1 7.1L12 21l8.8-8.3a5 5 0 0 0 0-7.1Z" />
    </>
  ),
  edit: (
    <>
      <path d="M12 20h9" />
      <path d="M16.5 3.5a2.1 2.1 0 0 1 3 3L8 18l-4 1 1-4 11.5-11.5Z" />
    </>
  ),
  trash: (
    <>
      <path d="M3 6h18M8 6V4h8v2M19 6l-1 15H6L5 6" />
      <path d="M10 11v6M14 11v6" />
    </>
  ),
};

export function Icon({ name, size = 20, ...rest }: IconProps) {
  return (
    <svg
      width={size}
      height={size}
      viewBox="0 0 24 24"
      fill="none"
      stroke="currentColor"
      strokeWidth={1.8}
      strokeLinecap="round"
      strokeLinejoin="round"
      aria-hidden="true"
      {...rest}
    >
      {name ? paths[name] : null}
    </svg>
  );
}

// 具名快捷组件，方便逐页替换
// 注意：SVG 原生属性含 name: string，需 Omit 避免与自定义 name 类型冲突
type NamedIconProps = Omit<SVGProps<SVGSVGElement>, 'name'>;
export const DashboardIcon = (p: NamedIconProps) => <Icon name="dashboard" {...p} />;
export const DesktopIcon = (p: NamedIconProps) => <Icon name="desktop" {...p} />;
export const AppsIcon = (p: NamedIconProps) => <Icon name="apps" {...p} />;
export const ServersIcon = (p: NamedIconProps) => <Icon name="servers" {...p} />;
export const ProfileIcon = (p: NamedIconProps) => <Icon name="profile" {...p} />;
export const UsersIcon = (p: NamedIconProps) => <Icon name="users" {...p} />;
export const AuditIcon = (p: NamedIconProps) => <Icon name="audit" {...p} />;
export const FarmsIcon = (p: NamedIconProps) => <Icon name="farms" {...p} />;
export const SecurityIcon = (p: NamedIconProps) => <Icon name="security" {...p} />;
export const PlusIcon = (p: NamedIconProps) => <Icon name="plus" {...p} />;
export const LogoutIcon = (p: NamedIconProps) => <Icon name="logout" {...p} />;
export const MenuIcon = (p: NamedIconProps) => <Icon name="menu" {...p} />;
export const SearchIcon = (p: NamedIconProps) => <Icon name="search" {...p} />;
export const BellIcon = (p: NamedIconProps) => <Icon name="bell" {...p} />;
export const CloseIcon = (p: NamedIconProps) => <Icon name="close" {...p} />;
export const CheckIcon = (p: NamedIconProps) => <Icon name="check" {...p} />;
export const AlertIcon = (p: NamedIconProps) => <Icon name="alert" {...p} />;
export const ClockIcon = (p: NamedIconProps) => <Icon name="clock" {...p} />;
export const KeyIcon = (p: NamedIconProps) => <Icon name="key" {...p} />;
export const MailIcon = (p: NamedIconProps) => <Icon name="mail" {...p} />;
export const LockIcon = (p: NamedIconProps) => <Icon name="lock" {...p} />;
export const BoxIcon = (p: NamedIconProps) => <Icon name="box" {...p} />;
export const PrinterIcon = (p: NamedIconProps) => <Icon name="printer" {...p} />;
export const WifiIcon = (p: NamedIconProps) => <Icon name="wifi" {...p} />;
export const ActivityIcon = (p: NamedIconProps) => <Icon name="activity" {...p} />;
export const ChevronLeftIcon = (p: NamedIconProps) => <Icon name="chevronLeft" {...p} />;
export const ChevronRightIcon = (p: NamedIconProps) => <Icon name="chevronRight" {...p} />;
export const HeartbeatIcon = (p: NamedIconProps) => <Icon name="heartbeat" {...p} />;
export const EditIcon = (p: NamedIconProps) => <Icon name="edit" {...p} />;
export const TrashIcon = (p: NamedIconProps) => <Icon name="trash" {...p} />;
