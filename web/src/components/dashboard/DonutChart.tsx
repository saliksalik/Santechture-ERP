import { formatModuleLabel, type DonutSegment } from "../../lib/dashboard";

export function DonutChart({ segments, total }: { segments: DonutSegment[]; total: number }) {
  const size = 168;
  const strokeWidth = 22;
  const radius = (size - strokeWidth) / 2;
  const circumference = 2 * Math.PI * radius;
  let offset = 0;
  const drawn = segments.map((segment) => {
    const length = segment.share * circumference;
    const item = { ...segment, length, offset };
    offset += length;
    return item;
  });

  return (
    <div className="relative mx-auto h-[168px] w-[168px]">
      <svg viewBox={`0 0 ${size} ${size}`} className="h-full w-full -rotate-90" role="img" aria-label="Audit events by module over the last 14 days">
        <circle
          cx={size / 2}
          cy={size / 2}
          r={radius}
          fill="none"
          strokeWidth={strokeWidth}
          style={{ stroke: "var(--color-line)" }}
          opacity={0.65}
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
      </svg>
      <div className="absolute inset-0 flex flex-col items-center justify-center">
        <span className="text-2xl font-bold leading-none tracking-tight text-ink">{total.toLocaleString()}</span>
        <span className="mt-1 text-[10px] font-semibold uppercase tracking-[0.12em] text-muted">Events</span>
      </div>
    </div>
  );
}
