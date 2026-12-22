import { useCallback, useEffect, useRef, useState, type PointerEvent as ReactPointerEvent, type ReactNode } from "react";

type SwipeActionTone = "approve" | "reject" | "warn" | "neutral";

type SwipeAction = {
  key: string;
  label: string;
  ariaLabel?: string;
  icon?: ReactNode;
  tone: SwipeActionTone;
  onAction: () => void;
  disabled?: boolean;
};

const toneClass: Record<SwipeActionTone, string> = {
  approve: "bg-emerald-600 text-white hover:bg-emerald-500",
  reject: "bg-red-600 text-white hover:bg-red-500",
  warn: "bg-amber-500 text-white hover:bg-amber-400",
  neutral: "bg-slate-600 text-white hover:bg-slate-500",
};

const actionWidth = 88;
const dragStartThreshold = 6;
const fastSwipeVelocity = 0.35;

export function SwipeActions({
  actions,
  children,
  className = "",
  contentClassName = "",
  disabled = false,
}: {
  actions: SwipeAction[];
  children: ReactNode;
  className?: string;
  contentClassName?: string;
  disabled?: boolean;
}) {
  const revealWidth = actions.length * actionWidth;
  const enabled = !disabled && actions.length > 0;
  const [offset, setOffset] = useState(0);
  const [dragging, setDragging] = useState(false);
  const [open, setOpen] = useState(false);
  const rootRef = useRef<HTMLDivElement>(null);
  const offsetRef = useRef(0);
  const gesture = useRef({
    pointerId: -1,
    startX: 0,
    startY: 0,
    startOffset: 0,
    lastX: 0,
    lastTime: 0,
    velocity: 0,
    axis: "" as "" | "x" | "y",
  });

  const applyOffset = useCallback((value: number) => {
    offsetRef.current = value;
    setOffset(value);
  }, []);

  const close = useCallback(() => {
    setOpen(false);
    setDragging(false);
    applyOffset(0);
  }, [applyOffset]);

  useEffect(() => {
    if (!enabled) {
      close();
    }
  }, [enabled, close]);

  useEffect(() => {
    if (!open) {
      return;
    }
    function onPointerDown(event: PointerEvent) {
      if (rootRef.current && !rootRef.current.contains(event.target as Node)) {
        close();
      }
    }
    function onKeyDown(event: KeyboardEvent) {
      if (event.key === "Escape") {
        close();
      }
    }
    document.addEventListener("pointerdown", onPointerDown);
    window.addEventListener("keydown", onKeyDown);
    return () => {
      document.removeEventListener("pointerdown", onPointerDown);
      window.removeEventListener("keydown", onKeyDown);
    };
  }, [open, close]);

  function onPointerDown(event: ReactPointerEvent<HTMLDivElement>) {
    if (!enabled || (event.pointerType === "mouse" && event.button !== 0)) {
      return;
    }
    const target = event.target as HTMLElement;
    if (target.closest("button, a, input, select, textarea, label")) {
      return;
    }
    const state = gesture.current;
    state.pointerId = event.pointerId;
    state.startX = event.clientX;
    state.startY = event.clientY;
    state.startOffset = offsetRef.current;
    state.lastX = event.clientX;
    state.lastTime = performance.now();
    state.velocity = 0;
    state.axis = "";
  }

  function onPointerMove(event: ReactPointerEvent<HTMLDivElement>) {
    const state = gesture.current;
    if (state.pointerId !== event.pointerId) {
      return;
    }
    const deltaX = event.clientX - state.startX;
    const deltaY = event.clientY - state.startY;
    if (state.axis === "") {
      if (Math.hypot(deltaX, deltaY) <= dragStartThreshold) {
        return;
      }
      if (Math.abs(deltaX) > Math.abs(deltaY)) {
        state.axis = "x";
        state.lastX = event.clientX;
        state.lastTime = performance.now();
        state.velocity = 0;
        setDragging(true);
        event.currentTarget.setPointerCapture(event.pointerId);
      } else {
        state.pointerId = -1;
        return;
      }
    }
    if (state.axis !== "x") {
      return;
    }
    const now = performance.now();
    state.velocity = (event.clientX - state.lastX) / Math.max(now - state.lastTime, 1);
    state.lastX = event.clientX;
    state.lastTime = now;
    applyOffset(Math.min(Math.max(state.startOffset - deltaX, 0), revealWidth));
  }

  function endGesture(event: ReactPointerEvent<HTMLDivElement>) {
    const state = gesture.current;
    if (state.pointerId !== event.pointerId) {
      return;
    }
    state.pointerId = -1;
    if (state.axis !== "x") {
      return;
    }
    if (event.currentTarget.hasPointerCapture(event.pointerId)) {
      event.currentTarget.releasePointerCapture(event.pointerId);
    }
    setDragging(false);
    const current = offsetRef.current;
    const flingOpen = state.velocity < -fastSwipeVelocity;
    const flingClose = state.velocity > fastSwipeVelocity;
    const shouldOpen = flingOpen || (!flingClose && current > revealWidth * 0.35);
    setOpen(shouldOpen);
    applyOffset(shouldOpen ? revealWidth : 0);
  }

  return (
    <div ref={rootRef} className={`relative overflow-hidden rounded-lg ${className}`}>
      {enabled && (
        <div className="absolute inset-y-0 right-0 z-0 flex" aria-hidden={!open}>
          {actions.map((action) => (
            <button
              key={action.key}
              type="button"
              tabIndex={open ? 0 : -1}
              aria-label={action.ariaLabel ?? action.label}
              disabled={action.disabled}
              onClick={() => {
                close();
                action.onAction();
              }}
              style={{ width: actionWidth }}
              className={`flex h-full flex-col items-center justify-center gap-1 text-[11px] font-semibold transition-colors focus:outline-none focus-visible:ring-2 focus-visible:ring-inset focus-visible:ring-white/70 disabled:opacity-60 ${toneClass[action.tone]}`}
            >
              {action.icon}
              {action.label}
            </button>
          ))}
        </div>
      )}
      <div
        onPointerDown={onPointerDown}
        onPointerMove={onPointerMove}
        onPointerUp={endGesture}
        onPointerCancel={endGesture}
        onDragStart={(event) => event.preventDefault()}
        style={{
          transform: `translate3d(${-offset}px, 0, 0)`,
          transition: dragging ? "none" : "transform 140ms cubic-bezier(0.2, 0.8, 0.2, 1)",
        }}
        className={`relative z-10 touch-pan-y will-change-transform ${dragging ? "select-none" : ""} ${contentClassName}`}
      >
        {children}
      </div>
    </div>
  );
}
