import createClient from "openapi-fetch";

import type { components, paths } from "./schema";

export type Schemas = components["schemas"];
export type TokenResponse = Schemas["TokenResponse"];
export type RoleResponse = Schemas["RoleResponse"];
export type PermissionResponse = Schemas["PermissionResponse"];
export type UserResponse = Schemas["UserResponse"];
export type SessionResponse = Schemas["SessionResponse"];
export type WorkflowDefinitionResponse = Schemas["WorkflowDefinitionResponse"];
export type WorkflowInstanceResponse = Schemas["WorkflowInstanceResponse"];
export type WorkflowTaskResponse = Schemas["WorkflowTaskResponse"];
export type WorkflowStepDefinition = Schemas["WorkflowStepDefinition"];
export type AuditEventPage = Schemas["AuditEventPage"];
export type AuditEventResponse = Schemas["AuditEventResponse"];
export type AuditVerifyResponse = Schemas["AuditVerifyResponse"];
export type AuditStatsResponse = Schemas["AuditStatsResponse"];
export type AuditModuleCount = Schemas["AuditModuleCount"];

export type ProblemDetails = {
  code?: string;
  title?: string;
  detail?: string;
  status?: number;
  [key: string]: unknown;
};

export class ApiError extends Error {
  readonly status: number;
  readonly code: string;
  readonly details: ProblemDetails;

  constructor(status: number, code: string, message: string, details: ProblemDetails) {
    super(message);
    this.name = "ApiError";
    this.status = status;
    this.code = code;
    this.details = details;
  }
}

let accessToken: string | null = null;
let stepUpToken: string | null = null;

export function setAccessToken(token: string | null) {
  accessToken = token;
}

export function setStepUpToken(token: string | null) {
  stepUpToken = token;
}

export const api = createClient<paths>({ baseUrl: "" });

api.use({
  onRequest({ request }) {
    if (accessToken) {
      request.headers.set("Authorization", `Bearer ${accessToken}`);
    }
    if (stepUpToken) {
      request.headers.set("X-MFA-Token", stepUpToken);
    }
    return request;
  },
});

type ApiResult<T> = { data?: T; error?: unknown; response: Response };

export async function unwrap<T>(input: Promise<ApiResult<T>> | ApiResult<T>): Promise<T> {
  const result = await input;
  if (!result.response.ok) {
    const problem = (result.error ?? {}) as ProblemDetails;
    const code = typeof problem.code === "string" ? problem.code : "ERROR";
    const message =
      typeof problem.detail === "string"
        ? problem.detail
        : typeof problem.title === "string"
          ? problem.title
          : `Request failed (${result.response.status})`;
    if (result.response.status === 401 && code === "AUTH_SESSION_REVOKED") {
      window.dispatchEvent(new Event("auth:unauthorized"));
    }
    if (result.response.status === 403 && problem.stepUpRequired === true) {
      setStepUpToken(null);
    }
    throw new ApiError(result.response.status, code, message, problem);
  }
  return result.data as T;
}

export function errorMessage(error: unknown): string {
  if (error instanceof Error) {
    return error.message;
  }
  return "Something went wrong. Try again.";
}
