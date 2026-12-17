/** 迷你趋势图：根据一组数据生成平滑折线 + 渐变面积，纯 SVG 无依赖 */
export default function Sparkline({
  data,
  color = '#4c8dff',
}: {
  data: number[];
  color?: string;
}) {
  if (!data.length) return null;
  const w = 100;
  const h = 34;
  const max = Math.max(...data, 1);
  const min = Math.min(...data, 0);
  const span = max - min || 1;

  const pts = data.map((v, i) => {
    const x = data.length === 1 ? w / 2 : (i / (data.length - 1)) * w;
    const y = h - 3 - ((v - min) / span) * (h - 8);
    return [x, y] as const;
  });

  // 简单的平滑：用中点作为二次贝塞尔控制
  let line = `M ${pts[0][0]} ${pts[0][1]}`;
  for (let i = 1; i < pts.length; i++) {
    const prev = pts[i - 1];
    const cur = pts[i];
    const cx = (prev[0] + cur[0]) / 2;
    line += ` Q ${cx} ${prev[1]}, ${cx} ${(prev[1] + cur[1]) / 2}`;
    line += ` T ${cur[0]} ${cur[1]}`;
  }
  const area = `${line} L ${pts[pts.length - 1][0]} ${h} L ${pts[0][0]} ${h} Z`;
  const gradId = `sg-${color.replace(/[^a-z0-9]/gi, '')}`;

  return (
    <svg className="sparkline" viewBox={`0 0 ${w} ${h}`} preserveAspectRatio="none" style={{ color }}>
      <defs>
        <linearGradient id={gradId} x1="0" y1="0" x2="0" y2="1">
          <stop offset="0%" stopColor={color} stopOpacity="0.5" />
          <stop offset="100%" stopColor={color} stopOpacity="0" />
        </linearGradient>
      </defs>
      <path className="area" d={area} fill={`url(#${gradId})`} stroke="none" />
      <path className="line" d={line} stroke={color} />
    </svg>
  );
}
