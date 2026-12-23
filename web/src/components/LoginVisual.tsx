const twinkleStars = [
  { left: "6%", top: "7%", delay: 0, size: 2 },
  { left: "13%", top: "17%", delay: 1.2, size: 1.5 },
  { left: "21%", top: "9%", delay: 2.1, size: 2 },
  { left: "29%", top: "22%", delay: 0.6, size: 1.5 },
  { left: "37%", top: "6%", delay: 1.8, size: 2 },
  { left: "45%", top: "15%", delay: 0.3, size: 1.5 },
  { left: "53%", top: "8%", delay: 2.6, size: 2 },
  { left: "61%", top: "20%", delay: 1.0, size: 1.5 },
  { left: "69%", top: "10%", delay: 2.2, size: 2 },
  { left: "77%", top: "6%", delay: 0.8, size: 1.5 },
  { left: "85%", top: "16%", delay: 1.6, size: 2 },
  { left: "93%", top: "9%", delay: 0.2, size: 1.5 },
  { left: "17%", top: "28%", delay: 2.8, size: 1.5 },
  { left: "42%", top: "27%", delay: 0.5, size: 1.5 },
  { left: "66%", top: "29%", delay: 1.4, size: 1.5 },
  { left: "88%", top: "26%", delay: 2.4, size: 1.5 },
];

export function LoginVisual() {
  return (
    <div aria-hidden="true" className="login-visual relative hidden overflow-hidden lg:block lg:flex-1">
      <img
        src="/login-visual.png"
        alt=""
        draggable={false}
        className="login-visual-art pointer-events-none absolute -left-[15%] bottom-0 w-[125%] max-w-none select-none"
      />
      <div className="login-visual-glow pointer-events-none absolute left-1/2 top-[52%] h-32 w-[110%] -translate-x-1/2 rounded-[100%] bg-[radial-gradient(ellipse_at_center,rgba(110,180,255,0.24),transparent_66%)] blur-2xl" />
      {twinkleStars.map((star, index) => (
        <span
          key={index}
          className="login-twinkle pointer-events-none absolute rounded-full bg-white/80"
          style={{ left: star.left, top: star.top, width: star.size, height: star.size, animationDelay: `${star.delay}s` }}
        />
      ))}
    </div>
  );
}
