/**
 * FleetTopology — RDS 服务器集群拓扑图
 *
 * 中心为网关节点，服务器节点按环形分布；每个节点用外圈负载环表达
 * currentSessions / maxSessions，用颜色表达状态。全部基于真实数据。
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
        <div className="fleet-empty-text">集群中暂无服务器节点</div>
        <div className="fleet-empty-hint">添加 RDS 节点后，拓扑图将呈现负载与状态</div>
      </div>
    );
  }

  return (
    <div className="fleet-stage">
      <svg viewBox="0 0 800 800" className="fleet-svg" role="img" aria-label="服务器集群拓扑图">
        {/* 参考网格 */}
        {[180, 250, 305].map(r => (
          <circle key={r} cx={CX} cy={CY} r={r} className="fleet-grid-ring" />
        ))}

        {/* 连接线 */}
        {nodes.map((node, i) => {
          const p = positions[i];
          const active = node.status === 'Online';
          return (
            <line
              key={`link-${node.id}`}
              x1={CX} y1={CY} x2={p.x} y2={p.y}
              className={`fleet-link${active ? ' active' : ''}`}
            />
          );
        })}

        {/* 中心网关节点 */}
        <g className="fleet-core">
          <circle cx={CX} cy={CY} r="46" className="fleet-core-body" />
          <text x={CX} y={CY + 4} className="fleet-core-label" textAnchor="middle">GATEWAY</text>
          <text x={CX} y={CY + 64} className="fleet-core-sub" textAnchor="middle">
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
              {selected && (
                <circle cx={p.x} cy={p.y} r={p.r + 9} className="fleet-node-select" />
              )}
              <circle cx={p.x} cy={p.y} r={p.r} className="fleet-node-track" />
              <circle
                cx={p.x} cy={p.y} r={p.r}
                className="fleet-node-load"
                stroke={ratio > 0.85 ? 'var(--danger)' : 'var(--primary)'}
                strokeDasharray={`${circ * ratio} ${circ}`}
                transform={`rotate(-90 ${p.x} ${p.y})`}
              />
              <circle cx={p.x} cy={p.y} r={p.r - 9} className="fleet-node-body" style={{ stroke: tone }} />
              <text x={p.x} y={p.y + 5} className="fleet-node-load-text" textAnchor="middle">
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
