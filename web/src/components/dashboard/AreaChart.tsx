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

export function AreaChart({ points, days = 14 }: { points: ChartPoint[]; days?: number }) {
  const width = 660;
  const height = 230;
  const pad = { top: 18, right: 12, bottom: 30, left: 40 };
  const innerWidth = width - pad.left - pad.right;
  const innerHeight = height - pad.top - pad.bottom;
  const maxValue = niceCeiling(Math.max(1, ...points.map((point) => point.count)));
  const slotWidth = points.length > 0 ? innerWidth / points.length : innerWidth;
  const barWidth = Math.max(4, Math.min(24, slotWidth * 0.52));
  const baseY = pad.top + innerHeight;
  const coords = points.map((point, index) => ({
    ...point,
    x: pad.left + slotWidth * (index + 0.5),
    height: Math.max(point.count > 0 ? 3 : 0, (point.count / maxValue) * innerHeight),
  }));
  const gridRatios = [0, 0.25, 0.5, 0.75, 1];
  const labelEvery = Math.max(1, Math.ceil(points.length / 6));

  return (
    <svg
      viewBox={`0 0 ${width} ${height}`}
      className="h-auto w-full"
      role="img"
      aria-label={`Audit events per day over the last ${days} days`}
    >
      <defs>
        <linearGradient id="auditBarFill" x1="0" y1="0" x2="0" y2="1">
          <stop offset="0%" style={{ stopColor: "var(--color-teal)" }} />
          <stop offset="100%" style={{ stopColor: "var(--color-accent-purple)", stopOpacity: 0.85 }} />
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
              strokeDasharray={ratio === 0 ? undefined : "2 4"}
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
      {coords.map((point, index) => {
        const barX = point.x - barWidth / 2;
        const barY = baseY - point.height;
        const radius = Math.min(barWidth / 2, 4);
        return (
          <g key={`${point.label}-${index}`}>
            <title>{`${point.label}: ${point.count} audit event${point.count === 1 ? "" : "s"}`}</title>
            <rect
              x={barX}
              y={barY}
              width={barWidth}
              height={point.height}
              rx={radius}
              fill="url(#auditBarFill)"
              opacity={point.count === 0 ? 0.18 : 0.92}
            />
            {point.count > 0 && (
              <rect x={barX} y={barY} width={barWidth} height={Math.min(3, point.height)} rx={Math.min(radius, 1.5)} fill="rgba(255,255,255,0.45)" />
            )}
            {(index % labelEvery === 0 || index === coords.length - 1) && (
              <text x={point.x} y={height - 9} textAnchor="middle" fontSize="10" style={{ fill: "var(--color-muted)" }}>
                {point.label}
              </text>
            )}
            <rect x={point.x - slotWidth / 2} y={pad.top} width={slotWidth} height={innerHeight} fill="transparent" />
          </g>
        );
      })}
    </svg>
  );
}
