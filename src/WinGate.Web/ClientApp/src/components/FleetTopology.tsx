/**
 * FleetTopology — RDS 服务器集群作战态势图
 *
 * 中心为网关节点，服务器节点按环形分布；每个节点用外圈负载环表达
 * currentSessions / maxSessions，用颜色表达状态，用脉冲表达心跳新鲜度。
 * 中心向节点发射数据流粒子，雷达扇形持续扫描。全部基于真实数据，无硬编码指标。
 */
import { useMemo } from 'react';

export interface FleetNode {
  id: string;
  hostname: string;
  ipAddress: string;
  port: number;
  maxSessions: number;
  currentSessions: number;
  status: string;
  lastHeartbeat: string | null;
  farmName: string | null;
  weight: number;
}

interface Props {
  nodes: FleetNode[];
  selectedId: string | null;
  onSelect: (id: string) => void;
}

const CX = 400;
const CY = 400;

const TONE: Record<string, string> = {
  Online: 'var(--success)',
  Maintenance: 'var(--warning)',
  Offline: 'var(--danger)',
};

function toneOf(status: string) {
  return TONE[status] ?? 'var(--text-muted)';
}

/** 心跳是否在 60 秒内（新鲜） */
function heartbeatFresh(value: string | null) {
  if (!value) return false;
  const t = new Date(value).getTime();
  if (Number.isNaN(t)) return false;
  return Date.now() - t < 60_000;
}

/** 环形布局：<=8 单环，>8 双环；返回每个节点的坐标与半径 */
function layout(count: number) {
  if (count === 0) return [];
  const rings = count <= 8 ? [count] : (() => {
    const first = Math.ceil(count / 2);
    return [first, count - first];
  })();
  const positions: { x: number; y: number; r: number }[] = [];
  rings.forEach((ringCount, ringIdx) => {
    const radius = rings.length === 1 ? 250 : (ringIdx === 0 ? 200 : 305);
    // 双环时错开半个角度，避免节点重叠
    const offset = rings.length > 1 && ringIdx === 1 ? Math.PI / ringCount : 0;
    for (let i = 0; i < ringCount; i++) {
      const angle = (i / ringCount) * Math.PI * 2 - Math.PI / 2 + offset;
      positions.push({
        x: CX + radius * Math.cos(angle),
        y: CY + radius * Math.sin(angle),
        r: ringIdx === 0 && rings.length > 1 ? 30 : 34,
      });
    }
  });
  return positions;
}

export default function FleetTopology({ nodes, selectedId, onSelect }: Props) {
  const positions = useMemo(() => layout(nodes.length), [nodes.length]);

  const totalLoad = nodes.reduce((sum, n) => sum + n.currentSessions, 0);
  const totalCap = nodes.reduce((sum, n) => sum + n.maxSessions, 0);
  const onlineCount = nodes.filter(n => n.status === 'Online').length;

  if (nodes.length === 0) {
    return (
      <div className="fleet-empty">
        <div className="fleet-empty-ring" />
        <div className="fleet-empty-text">集群中暂无服务器节点</div>
        <div className="fleet-empty-hint">添加 RDS 节点后，拓扑图将实时呈现负载与心跳</div>
      </div>
    );
  }

  return (
    <div className="fleet-stage">
      <svg viewBox="0 0 800 800" className="fleet-svg" role="img" aria-label="服务器集群拓扑态势图">
        <defs>
          <radialGradient id="fleetCore" cx="50%" cy="50%" r="50%">
            <stop offset="0%" stopColor="var(--primary)" stopOpacity="0.55" />
            <stop offset="60%" stopColor="var(--primary)" stopOpacity="0.12" />
            <stop offset="100%" stopColor="var(--primary)" stopOpacity="0" />
          </radialGradient>
          <linearGradient id="radarSweep" x1="0" y1="0" x2="1" y2="1">
            <stop offset="0%" stopColor="var(--primary)" stopOpacity="0.22" />
            <stop offset="100%" stopColor="var(--primary)" stopOpacity="0" />
          </linearGradient>
          <linearGradient id="loadGradient" x1="0" y1="0" x2="1" y2="1">
            <stop offset="0%" stopColor="var(--primary)" />
            <stop offset="100%" stopColor="var(--purple)" />
          </linearGradient>
          <filter id="nodeGlow" x="-60%" y="-60%" width="220%" height="220%">
            <feGaussianBlur stdDeviation="6" result="blur" />
            <feMerge>
              <feMergeNode in="blur" />
              <feMergeNode in="SourceGraphic" />
            </feMerge>
          </filter>
        </defs>

        {/* 同心参考网格 */}
        {[110, 200, 250, 305, 360].map(r => (
          <circle key={r} cx={CX} cy={CY} r={r} className="fleet-grid-ring" />
        ))}
        {Array.from({ length: 12 }).map((_, i) => {
          const a = (i / 12) * Math.PI * 2;
          return (
            <line
              key={i}
              x1={CX + 110 * Math.cos(a)} y1={CY + 110 * Math.sin(a)}
              x2={CX + 360 * Math.cos(a)} y2={CY + 360 * Math.sin(a)}
              className="fleet-grid-spoke"
            />
          );
        })}

        {/* 雷达扫描扇形 */}
        <g className="fleet-radar" style={{ transformOrigin: `${CX}px ${CY}px` }}>
          <path
            d={`M ${CX} ${CY} L ${CX + 360} ${CY} A 360 360 0 0 0 ${CX + 360 * Math.cos(0.7)} ${CY + 360 * Math.sin(0.7)} Z`}
            fill="url(#radarSweep)"
          />
        </g>

        {/* 连接线 + 数据流粒子 */}
        {nodes.map((node, i) => {
          const p = positions[i];
          const line = `M ${CX} ${CY} L ${p.x} ${p.y}`;
          const active = node.status === 'Online' && heartbeatFresh(node.lastHeartbeat);
          return (
            <g key={`link-${node.id}`}>
              <path d={line} className={`fleet-link${active ? ' active' : ''}`} />
              {active && (
                <circle r="3.2" className="fleet-packet" fill="var(--primary)">
                  <animateMotion
                    dur={`${1.6 + (i % 5) * 0.35}s`}
                    repeatCount="indefinite"
                    path={line}
                    begin={`${(i % 7) * 0.22}s`}
                  />
                </circle>
              )}
            </g>
          );
        })}

        {/* 中心网关节点 */}
        <g className="fleet-core">
          <circle cx={CX} cy={CY} r="100" fill="url(#fleetCore)" />
          <circle cx={CX} cy={CY} r="58" className="fleet-core-ring" />
          <circle cx={CX} cy={CY} r="46" className="fleet-core-ring-2" />
          <circle cx={CX} cy={CY} r="9" className="fleet-core-dot" filter="url(#nodeGlow)" />
          <text x={CX} y={CY - 70} className="fleet-core-label" textAnchor="middle">GATEWAY</text>
          <text x={CX} y={CY + 84} className="fleet-core-sub" textAnchor="middle">
            {onlineCount}/{nodes.length} 在线
          </text>
        </g>

        {/* 服务器节点 */}
        {nodes.map((node, i) => {
          const p = positions[i];
          const tone = toneOf(node.status);
          const ratio = node.maxSessions > 0
            ? Math.min(node.currentSessions / node.maxSessions, 1) : 0;
          const circ = 2 * Math.PI * p.r;
          const selected = selectedId === node.id;
          const fresh = heartbeatFresh(node.lastHeartbeat);
          return (
            <g
              key={node.id}
              className={`fleet-node${selected ? ' selected' : ''}`}
              onClick={() => onSelect(node.id)}
              role="button"
              tabIndex={0}
              onKeyDown={e => { if (e.key === 'Enter' || e.key === ' ') onSelect(node.id); }}
              aria-label={`${node.hostname} ${node.status} 会话 ${node.currentSessions}/${node.maxSessions}`}
            >
              {selected && <circle cx={p.x} cy={p.y} r={p.r + 16} className="fleet-node-select" />}
              {fresh && node.status === 'Online' && (
                <circle cx={p.x} cy={p.y} r={p.r + 8} className="fleet-node-pulse" style={{ stroke: tone }} />
              )}
              {/* 负载底环 */}
              <circle cx={p.x} cy={p.y} r={p.r} className="fleet-node-track" />
              {/* 负载进度环 */}
              <circle
                cx={p.x} cy={p.y} r={p.r}
                className="fleet-node-load"
                stroke={ratio > 0.85 ? 'var(--danger)' : 'url(#loadGradient)'}
                strokeDasharray={`${circ * ratio} ${circ}`}
                transform={`rotate(-90 ${p.x} ${p.y})`}
              />
              {/* 节点主体 */}
              <circle cx={p.x} cy={p.y} r={p.r - 10} className="fleet-node-body" style={{ stroke: tone }} />
              {/* 节点中心仅显示负载数字，名称与 IP 移到节点下方，避免环内文字挤压 */}
              <text x={p.x} y={p.y + 5} className="fleet-node-load-text" textAnchor="middle" style={{ fill: tone }}>
                {node.currentSessions}/{node.maxSessions}
              </text>
              <text x={p.x} y={p.y + p.r + 18} className="fleet-node-name" textAnchor="middle">
                {node.hostname.length > 13 ? node.hostname.slice(0, 12) + '…' : node.hostname}
              </text>
              <text x={p.x} y={p.y + p.r + 32} className="fleet-node-ip" textAnchor="middle">{node.ipAddress}</text>
            </g>
          );
        })}
      </svg>

      {/* 图例 */}
      <div className="fleet-legend">
        <span><i className="legend-dot" style={{ background: 'var(--success)' }} />在线</span>
        <span><i className="legend-dot" style={{ background: 'var(--warning)' }} />维护</span>
        <span><i className="legend-dot" style={{ background: 'var(--danger)' }} />离线</span>
        <span className="legend-sep" />
        <span>负载 {totalLoad}/{totalCap}</span>
        <span className="legend-sep" />
        <span>点击节点查看详情</span>
      </div>
    </div>
  );
}
