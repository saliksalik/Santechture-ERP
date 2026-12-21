import { createContext, useCallback, useContext, useEffect, useMemo, useState, type ReactNode } from "react";

import { queryClient } from "../queryClient";
import { ApiError, api, setAccessToken, setStepUpToken, unwrap, type Schemas, type TokenResponse } from "../api/client";

export type AuthUser = {
  id: string;
  email: string;
  name: string;
  roles: string[];
  permissions: string[];
};

export type MfaChallenge = {
  email: string;
  challengeToken: string;
  expiresInSeconds: number;
};

export type LoginOutcome = { status: "authenticated" } | { status: "mfa"; challenge: MfaChallenge };

type AuthContextValue = {
  user: AuthUser | null;
  initializing: boolean;
  mustChangePassword: boolean;
  mfaEnrollmentRequired: boolean;
  login: (email: string, password: string) => Promise<LoginOutcome>;
  verifyMfa: (challengeToken: string, code: string) => Promise<void>;
  logout: () => Promise<void>;
  requestStepUp: (code: string) => Promise<number>;
  completeMfaEnrollment: () => void;
  completePasswordChange: () => void;
  hasPermission: (permission: string) => boolean;
};

const AuthContext = createContext<AuthContextValue | null>(null);

function claimValues(claims: Record<string, unknown>, key: string): string[] {
  const value = claims[key];
  if (Array.isArray(value)) {
    return value.filter((item): item is string => typeof item === "string");
  }
  return typeof value === "string" ? [value] : [];
}

function decodeJwt(token: string): Record<string, unknown> {
  const segment = token.split(".")[1] ?? "";
  const normalized = segment.replace(/-/g, "+").replace(/_/g, "/");
  const padded = normalized.padEnd(normalized.length + ((4 - (normalized.length % 4)) % 4), "=");
  return JSON.parse(atob(padded)) as Record<string, unknown>;
}

function toAuthUser(accessToken: string): AuthUser {
  const claims = decodeJwt(accessToken);
  return {
    id: String(claims.sub ?? ""),
    email: String(claims.email ?? ""),
    name: String(claims.name ?? ""),
    roles: claimValues(claims, "role"),
    permissions: claimValues(claims, "perm"),
  };
}

export function AuthProvider({ children }: { children: ReactNode }) {
  const [user, setUser] = useState<AuthUser | null>(null);
  const [initializing, setInitializing] = useState(true);
  const [mustChangePassword, setMustChangePassword] = useState(false);
  const [mfaEnrollmentRequired, setMfaEnrollmentRequired] = useState(false);

  const applyToken = useCallback((token: TokenResponse) => {
    setAccessToken(token.accessToken);
    setUser(toAuthUser(token.accessToken));
    setMustChangePassword(token.mustChangePassword);
    setMfaEnrollmentRequired(token.mfaEnrollmentRequired);
  }, []);

  const clear = useCallback(() => {
    setAccessToken(null);
    setStepUpToken(null);
    setUser(null);
    setMustChangePassword(false);
    setMfaEnrollmentRequired(false);
    queryClient.clear();
  }, []);

  useEffect(() => {
    let cancelled = false;
    void (async () => {
      try {
        const token = await unwrap<TokenResponse>(api.POST("/api/v1/auth/refresh", {}));
        if (!cancelled) {
          applyToken(token);
        }
      } catch {
        if (!cancelled) {
          clear();
        }
      } finally {
        if (!cancelled) {
          setInitializing(false);
        }
      }
    })();
    return () => {
      cancelled = true;
    };
  }, [applyToken, clear]);

  useEffect(() => {
    const onUnauthorized = () => clear();
    window.addEventListener("auth:unauthorized", onUnauthorized);
    return () => window.removeEventListener("auth:unauthorized", onUnauthorized);
  }, [clear]);

  const login = useCallback(
    async (email: string, password: string): Promise<LoginOutcome> => {
      try {
        const token = await unwrap<TokenResponse>(api.POST("/api/v1/auth/login", { body: { email, password } }));
        applyToken(token);
        return { status: "authenticated" };
      } catch (error) {
        if (error instanceof ApiError && error.code === "AUTH_MFA_REQUIRED" && typeof error.details.challengeToken === "string") {
          return {
            status: "mfa",
            challenge: {
              email,
              challengeToken: error.details.challengeToken,
              expiresInSeconds: Number(error.details.expiresInSeconds ?? 300),
            },
          };
        }
        throw error;
      }
    },
    [applyToken],
  );

  const verifyMfa = useCallback(
    async (challengeToken: string, code: string) => {
      const token = await unwrap<TokenResponse>(api.POST("/api/v1/auth/mfa/verify", { body: { challengeToken, code } }));
      applyToken(token);
    },
    [applyToken],
  );

  const logout = useCallback(async () => {
    try {
      await api.POST("/api/v1/auth/logout", {});
    } catch {
      // Local session is cleared even when the server session already expired.
    }
    clear();
  }, [clear]);

  const requestStepUp = useCallback(async (code: string) => {
    const result = await unwrap<Schemas["MfaStepUpResponse"]>(api.POST("/api/v1/auth/mfa/step-up", { body: { code } }));
    setStepUpToken(result.mfaToken);
    return Number(result.expiresInSeconds);
  }, []);

  const completeMfaEnrollment = useCallback(() => setMfaEnrollmentRequired(false), []);
  const completePasswordChange = useCallback(() => setMustChangePassword(false), []);
  const hasPermission = useCallback((permission: string) => user?.permissions.includes(permission) ?? false, [user]);

  const value = useMemo<AuthContextValue>(
    () => ({
      user,
      initializing,
      mustChangePassword,
      mfaEnrollmentRequired,
      login,
      verifyMfa,
      logout,
      requestStepUp,
      completeMfaEnrollment,
      completePasswordChange,
      hasPermission,
    }),
    [
      user,
      initializing,
      mustChangePassword,
      mfaEnrollmentRequired,
      login,
      verifyMfa,
      logout,
      requestStepUp,
      completeMfaEnrollment,
      completePasswordChange,
      hasPermission,
    ],
  );

  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>;
}

export function useAuth(): AuthContextValue {
  const context = useContext(AuthContext);
  if (!context) {
    throw new Error("useAuth must be used inside AuthProvider");
  }
  return context;
}
