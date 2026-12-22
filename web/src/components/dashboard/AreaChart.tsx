import type { ChartPoint } from "../../lib/dashboard";

function niceCeiling(value: number) {
  if (value <= 4) {
    return 4;
  }
  const exponent = 10 ** Math.floor(Math.log10(value));
  const fraction = value / exponent;
  const nice = fraction <= 1 ? 1 : fraction <= 2 ? 2 : fraction <= 5 ? 5 : 10;
  return nice * exponent;
}

export function AreaChart({ points }: { points: ChartPoint[] }) {
  const width = 660;
  const height = 230;
  const pad = { top: 16, right: 14, bottom: 28, left: 40 };
  const innerWidth = width - pad.left - pad.right;
  const innerHeight = height - pad.top - pad.bottom;
  const maxValue = niceCeiling(Math.max(1, ...points.map((point) => point.count)));
  const stepX = points.length > 1 ? innerWidth / (points.length - 1) : 0;
  const baseY = pad.top + innerHeight;
  const coords = points.map((point, index) => ({
    ...point,
    x: pad.left + index * stepX,
    y: pad.top + innerHeight - (point.count / maxValue) * innerHeight,
  }));
  const linePath = coords
    .map((point, index) => {
      if (index === 0) {
        return `M ${point.x.toFixed(1)} ${point.y.toFixed(1)}`;
      }
      const previous = coords[index - 1];
      const midX = ((previous.x + point.x) / 2).toFixed(1);
      return `C ${midX} ${previous.y.toFixed(1)}, ${midX} ${point.y.toFixed(1)}, ${point.x.toFixed(1)} ${point.y.toFixed(1)}`;
    })
    .join(" ");
  const lastPoint = coords[coords.length - 1];
  const firstPoint = coords[0];
  const areaPath = `${linePath} L ${lastPoint.x.toFixed(1)} ${baseY} L ${firstPoint.x.toFixed(1)} ${baseY} Z`;
  const gridRatios = [0, 0.25, 0.5, 0.75, 1];
  const labelEvery = Math.max(1, Math.ceil(points.length / 5));

  return (
    <svg viewBox={`0 0 ${width} ${height}`} className="h-auto w-full" role="img" aria-label="Audit events per day over the last 14 days">
      <defs>
        <linearGradient id="auditAreaFill" x1="0" y1="0" x2="0" y2="1">
          <stop offset="0%" style={{ stopColor: "var(--color-teal)", stopOpacity: 0.28 }} />
          <stop offset="100%" style={{ stopColor: "var(--color-teal)", stopOpacity: 0.02 }} />
        </linearGradient>
      </defs>
      {gridRatios.map((ratio) => {
        const y = pad.top + innerHeight - ratio * innerHeight;
        const rawLabel = maxValue * ratio;
        return (
          <g key={ratio}>
            <line
              x1={pad.left}
              x2={width - pad.right}
              y1={y}
              y2={y}
              strokeDasharray={ratio === 0 ? undefined : "3 5"}
              style={{ stroke: "var(--color-line)" }}
            />
            {Number.isInteger(rawLabel) && (
              <text x={pad.left - 8} y={y + 3} textAnchor="end" fontSize="10" style={{ fill: "var(--color-muted)" }}>
                {rawLabel}
              </text>
            )}
          </g>
        );
      })}
      <path d={areaPath} fill="url(#auditAreaFill)" />
      <path d={linePath} fill="none" style={{ stroke: "var(--color-teal)" }} strokeWidth="2.5" strokeLinecap="round" />
      {coords.map((point, index) => (
        <g key={`${point.label}-${index}`}>
          <title>{`${point.label}: ${point.count} audit event${point.count === 1 ? "" : "s"}`}</title>
          {(index % labelEvery === 0 || index === coords.length - 1) && (
            <text x={point.x} y={height - 8} textAnchor="middle" fontSize="10" style={{ fill: "var(--color-muted)" }}>
              {point.label}
            </text>
          )}
          <circle cx={point.x} cy={point.y} r="2.6" style={{ fill: "var(--color-card)", stroke: "var(--color-teal)" }} strokeWidth="1.8" />
          <circle cx={point.x} cy={point.y} r="11" fill="transparent" />
        </g>
      ))}
    </svg>
  );
}
