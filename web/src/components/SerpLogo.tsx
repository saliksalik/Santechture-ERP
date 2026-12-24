import { useId } from "react";

export function SerpLogo({ size = 68, className = "" }: { size?: number; className?: string }) {
  const uid = useId().replace(/:/g, "");
  const strokeId = `serp-logo-stroke-${uid}`;
  const fillId = `serp-logo-fill-${uid}`;
  return (
    <svg width={size} height={size} viewBox="0 0 64 64" fill="none" aria-hidden="true" className={className}>
      <defs>
        <linearGradient id={strokeId} x1="10" y1="6" x2="54" y2="58" gradientUnits="userSpaceOnUse">
          <stop stopColor="#bfdbfe" />
          <stop offset="0.5" stopColor="#3b82f6" />
          <stop offset="1" stopColor="#1d4ed8" />
        </linearGradient>
        <radialGradient id={fillId} cx="50%" cy="45%" r="60%">
          <stop stopColor="rgba(59,130,246,0.32)" />
          <stop offset="1" stopColor="rgba(8,24,52,0.25)" />
        </radialGradient>
      </defs>
      <path d="M32 4.5 56.5 18.7v26.6L32 59.5 7.5 45.3V18.7L32 4.5Z" fill={`url(#${fillId})`} />
      <g className="serp-logo-orbit">
        <path
          d="M32 4.5 56.5 18.7v26.6L32 59.5 7.5 45.3V18.7L32 4.5Z"
          stroke={`url(#${strokeId})`}
          strokeWidth="1.6"
          strokeLinejoin="round"
        />
        <path
          d="M32 12.5 49.7 22.8v17.9L32 51 14.3 40.7V22.8L32 12.5Z"
          stroke="rgba(147,197,253,0.35)"
          strokeWidth="1"
          strokeLinejoin="round"
        />
        <circle cx="32" cy="6.4" r="2" fill="#bfdbfe" />
        <circle cx="55.6" cy="19.2" r="2" fill="#93c5fd" />
        <circle cx="55.6" cy="44.8" r="2" fill="#60a5fa" />
        <circle cx="32" cy="57.6" r="2" fill="#93c5fd" />
        <circle cx="8.4" cy="44.8" r="2" fill="#60a5fa" />
        <circle cx="8.4" cy="19.2" r="2" fill="#bfdbfe" />
      </g>
      <path d="M23 25.5C26.5 20.8 37.5 20.8 41 25.5" stroke="rgba(191,219,254,0.85)" strokeWidth="1.4" strokeLinecap="round" />
      <path d="M26.4 29.2C28.6 26.4 35.4 26.4 37.6 29.2" stroke="rgba(147,197,253,0.8)" strokeWidth="1.3" strokeLinecap="round" />
      <path
        d="M32 30.5 25.8 43.5h12.4L32 30.5Z"
        fill="rgba(37,99,235,0.2)"
        stroke={`url(#${strokeId})`}
        strokeWidth="1.5"
        strokeLinejoin="round"
      />
      <path d="M30 38.8h4M32 30.5v-8" stroke="rgba(191,219,254,0.85)" strokeWidth="1.3" strokeLinecap="round" />
      <circle cx="32" cy="21.8" r="2.4" fill="#dbeafe" />
    </svg>
  );
}
