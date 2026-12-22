const networkNodes = [
  { cx: 118, cy: 172, r: 2.6, twinkle: true },
  { cx: 286, cy: 138, r: 3, twinkle: false },
  { cx: 136, cy: 274, r: 2.4, twinkle: false },
  { cx: 302, cy: 252, r: 2.8, twinkle: true },
  { cx: 210, cy: 110, r: 2.4, twinkle: false },
  { cx: 210, cy: 312, r: 2.6, twinkle: true },
  { cx: 164, cy: 208, r: 2.2, twinkle: false },
  { cx: 258, cy: 196, r: 2.6, twinkle: true },
  { cx: 196, cy: 150, r: 2.2, twinkle: false },
  { cx: 238, cy: 264, r: 2.4, twinkle: false },
];

export function LoginVisual() {
  return (
    <div
      aria-hidden="true"
      className="relative hidden overflow-hidden bg-[linear-gradient(145deg,#04122e_0%,#0a2463_35%,#0f3f9e_70%,#1b5fd8_100%)] lg:block"
    >
      <div className="pointer-events-none absolute inset-0 bg-[radial-gradient(circle_at_50%_45%,rgba(96,165,250,0.3)_0%,transparent_62%)]" />
      <div className="login-grid pointer-events-none absolute inset-0 opacity-80" />

      <svg viewBox="0 0 420 420" preserveAspectRatio="xMidYMid slice" className="pointer-events-none absolute inset-0 h-full w-full">
        <defs>
          <radialGradient id="loginGlobeGlow" cx="50%" cy="50%" r="50%">
            <stop offset="0%" stopColor="rgba(96,165,250,0.5)" />
            <stop offset="55%" stopColor="rgba(37,99,235,0.16)" />
            <stop offset="100%" stopColor="rgba(6,23,55,0)" />
          </radialGradient>
          <radialGradient id="loginGlobeFill" cx="42%" cy="38%" r="70%">
            <stop offset="0%" stopColor="rgba(147,197,253,0.34)" />
            <stop offset="55%" stopColor="rgba(37,99,235,0.24)" />
            <stop offset="100%" stopColor="rgba(6,23,55,0.2)" />
          </radialGradient>
          <linearGradient id="loginOrbitA" x1="0%" y1="0%" x2="100%" y2="100%">
            <stop offset="0%" stopColor="rgba(147,197,253,0.6)" />
            <stop offset="50%" stopColor="rgba(255,255,255,0.14)" />
            <stop offset="100%" stopColor="rgba(56,189,248,0.55)" />
          </linearGradient>
          <linearGradient id="loginOrbitB" x1="100%" y1="0%" x2="0%" y2="100%">
            <stop offset="0%" stopColor="rgba(255,255,255,0.34)" />
            <stop offset="100%" stopColor="rgba(147,197,253,0.05)" />
          </linearGradient>
          <clipPath id="loginGlobeClip">
            <circle cx="210" cy="210" r="116" />
          </clipPath>
        </defs>

        <circle cx="210" cy="210" r="205" fill="url(#loginGlobeGlow)" />

        <circle
          className="login-radar"
          cx="210"
          cy="210"
          r="116"
          fill="none"
          stroke="rgba(191,219,254,0.38)"
          strokeWidth="1"
          style={{ transformOrigin: "210px 210px" }}
        />
        <circle
          className="login-radar login-radar-delayed"
          cx="210"
          cy="210"
          r="116"
          fill="none"
          stroke="rgba(125,211,252,0.32)"
          strokeWidth="1"
          style={{ transformOrigin: "210px 210px" }}
        />

        <g className="login-spin-reverse" style={{ transformOrigin: "210px 210px" }}>
          <circle
            cx="210"
            cy="210"
            r="176"
            fill="none"
            stroke="rgba(255,255,255,0.16)"
            strokeWidth="1"
            strokeDasharray="4 8"
          />
        </g>

        <ellipse cx="210" cy="210" rx="192" ry="72" fill="none" stroke="url(#loginOrbitA)" strokeWidth="1.25" transform="rotate(-24 210 210)" />
        <ellipse
          className="login-dash"
          cx="210"
          cy="210"
          rx="158"
          ry="54"
          fill="none"
          stroke="url(#loginOrbitB)"
          strokeWidth="1"
          strokeDasharray="6 5"
          transform="rotate(26 210 210)"
        />

        <g clipPath="url(#loginGlobeClip)">
          <circle cx="210" cy="210" r="116" fill="url(#loginGlobeFill)" />

          <g fill="rgba(191,219,254,0.14)">
            <path d="M 118 138 C 140 112, 172 116, 188 138 C 180 156, 160 166, 140 162 C 128 158, 120 150, 118 138 Z" />
            <path d="M 214 190 C 232 176, 262 182, 272 202 C 266 222, 246 232, 228 226 C 216 220, 210 206, 214 190 Z" />
            <path d="M 142 238 C 158 228, 180 236, 184 254 C 178 272, 158 282, 144 272 C 134 262, 134 248, 142 238 Z" />
          </g>

          <g fill="none" stroke="rgba(191,217,254,0.34)" strokeWidth="0.9">
            <ellipse cx="210" cy="210" rx="38" ry="116" />
            <ellipse cx="210" cy="210" rx="76" ry="116" />
            <ellipse cx="210" cy="210" rx="116" ry="38" />
            <ellipse cx="210" cy="210" rx="116" ry="76" />
            <line x1="94" y1="210" x2="326" y2="210" />
          </g>
          <circle cx="210" cy="210" r="116" fill="none" stroke="rgba(219,234,254,0.55)" strokeWidth="1.4" />
        </g>

        <g fill="none" stroke="rgba(191,219,254,0.42)" strokeWidth="1">
          <path d="M 118 172 Q 190 96 286 138" />
          <path d="M 136 274 Q 214 320 302 252" />
          <path d="M 210 110 Q 250 190 302 252" strokeDasharray="4 5" />
          <path d="M 118 172 Q 170 208 210 312" strokeDasharray="4 5" />
          <path d="M 164 208 Q 214 170 258 196" stroke="rgba(147,197,253,0.3)" />
        </g>

        <g>
          {networkNodes.map((node, index) => (
            <g key={`${node.cx}-${node.cy}`} className={node.twinkle ? (index % 4 === 0 ? "login-twinkle" : "login-twinkle-delay") : undefined}>
              <circle cx={node.cx} cy={node.cy} r={node.r * 3.6} fill="rgba(125,211,252,0.16)" />
              <circle cx={node.cx} cy={node.cy} r={node.r * 1.9} fill="rgba(125,211,252,0.32)" />
              <circle cx={node.cx} cy={node.cy} r={node.r} fill="#e0f2fe" />
            </g>
          ))}
        </g>

        <g className="login-orbit" style={{ transformOrigin: "210px 210px" }}>
          <circle cx="210" cy="34" r="3" fill="#e0f2fe" />
          <circle cx="210" cy="34" r="6" fill="none" stroke="rgba(186,230,253,0.55)" strokeWidth="1" />
        </g>
        <g className="login-orbit-fast" style={{ transformOrigin: "210px 210px" }}>
          <circle cx="210" cy="386" r="2.4" fill="#7dd3fc" />
        </g>

        <g fill="#e0f2fe">
          <circle className="login-twinkle" cx="58" cy="92" r="1.8" />
          <circle className="login-twinkle-delay" cx="368" cy="122" r="2" />
          <circle className="login-twinkle" cx="46" cy="312" r="1.7" />
          <circle className="login-twinkle-delay" cx="372" cy="296" r="1.9" />
          <circle className="login-twinkle" cx="104" cy="376" r="1.5" />
          <circle className="login-twinkle-delay" cx="330" cy="62" r="1.6" />
        </g>
      </svg>
    </div>
  );
}
