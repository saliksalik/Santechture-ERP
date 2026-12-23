import { formatModuleLabel, type DonutSegment } from "../../lib/dashboard";

export function DonutChart({ segments, total, days = 14 }: { segments: DonutSegment[]; total: number; days?: number }) {
  const size = 176;
  const strokeWidth = 20;
  const radius = (size - strokeWidth) / 2;
  const circumference = 2 * Math.PI * radius;
  let offset = 0;
  const drawn = segments.map((segment) => {
    const length = segment.share * circumference;
    const item = { ...segment, length, offset };
    offset += length;
    return item;
  });
  const ticks = Array.from({ length: 36 }, (_, index) => index * 10);

  return (
    <div className="relative mx-auto h-[176px] w-[176px]">
      <svg
        viewBox={`0 0 ${size} ${size}`}
        className="h-full w-full"
        role="img"
        aria-label={`Audit events by module over the last ${days} days`}
      >
        <g style={{ stroke: "var(--color-line)" }} strokeWidth="1">
          {ticks.map((angle) => {
            const radians = ((angle - 90) * Math.PI) / 180;
            const outer = size / 2 - 4;
            const inner = outer - (angle % 30 === 0 ? 5 : 2.5);
            return (
              <line
                key={angle}
                x1={size / 2 + Math.cos(radians) * inner}
                y1={size / 2 + Math.sin(radians) * inner}
                x2={size / 2 + Math.cos(radians) * outer}
                y2={size / 2 + Math.sin(radians) * outer}
              />
            );
          })}
        </g>
        <g transform={`rotate(-90 ${size / 2} ${size / 2})`}>
          <circle
            cx={size / 2}
            cy={size / 2}
            r={radius}
            fill="none"
            strokeWidth={strokeWidth}
            style={{ stroke: "var(--color-teal-soft)" }}
          />
          {drawn.map((segment) => (
            <circle
              key={segment.name}
              cx={size / 2}
              cy={size / 2}
              r={radius}
              fill="none"
              stroke={segment.color}
              strokeWidth={strokeWidth}
              strokeDasharray={`${Math.max(segment.length - 1.5, 0.5)} ${circumference}`}
              strokeDashoffset={-segment.offset}
            >
              <title>{`${formatModuleLabel(segment.name)}: ${segment.count} events (${Math.round(segment.share * 100)}%)`}</title>
            </circle>
          ))}
        </g>
      </svg>
      <div className="absolute inset-0 flex flex-col items-center justify-center">
        <span className="text-[28px] font-bold leading-none tracking-tight text-ink">{total.toLocaleString()}</span>
        <span className="mt-1 text-[10px] font-semibold uppercase tracking-[0.16em] text-muted">Events</span>
      </div>
    </div>
  );
}
