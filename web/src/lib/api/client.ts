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

export type AccountResponse = Schemas["AccountResponse"];
export type TaxRuleResponse = Schemas["TaxRuleResponse"];
export type PeriodResponse = Schemas["PeriodResponse"];
export type BudgetResponse = Schemas["BudgetResponse"];
export type JournalResponse = Schemas["JournalResponse"];
export type TrialBalanceResponse = Schemas["TrialBalanceResponse"];
export type ApReconciliationResponse = Schemas["ApReconciliationResponse"];

export type ItemResponse = Schemas["ItemResponse"];
export type WarehouseNode = Schemas["WarehouseNode"];
export type StockOnHandRow = Schemas["StockOnHandRow"];
export type StockLedgerPage = Schemas["StockLedgerPage"];
export type IssueStockResponse = Schemas["IssueStockResponse"];
export type TransferResponse = Schemas["TransferResponse"];
export type CycleCountResponse = Schemas["CycleCountResponse"];
export type ReplenishmentSuggestion = Schemas["ReplenishmentSuggestion"];
export type InventoryAlertResponse = Schemas["InventoryAlertResponse"];

export type VendorResponse = Schemas["VendorResponse"];
export type PurchaseRequestResponse = Schemas["PurchaseRequestResponse"];
export type BudgetAvailabilityResponse = Schemas["BudgetAvailabilityResponse"];
export type PurchaseOrderResponse = Schemas["PurchaseOrderResponse"];
export type GateCheckResponse = Schemas["GateCheckResponse"];
export type GoodsReceiptResponse = Schemas["GoodsReceiptResponse"];
export type GoodsReturnResponse = Schemas["GoodsReturnResponse"];
export type VendorInvoiceResponse = Schemas["VendorInvoiceResponse"];
export type PaymentProposalResponse = Schemas["PaymentProposalResponse"];
export type PaymentResponse = Schemas["PaymentResponse"];
export type LandedCostResponse = Schemas["LandedCostResponse"];

export type WorkCentreResponse = Schemas["WorkCentreResponse"];
export type BomResponse = Schemas["BomResponse"];
export type CostRollupResponse = Schemas["CostRollupResponse"];
export type MrpResponse = Schemas["MrpResponse"];
export type ProductionOrderResponse = Schemas["ProductionOrderResponse"];
export type ProductionVarianceResponse = Schemas["ProductionVarianceResponse"];
export type MesPostbackResponse = Schemas["MesPostbackResponse"];
export type OeeRowResponse = Schemas["OeeRowResponse"];

export type AssetResponse = Schemas["AssetResponse"];
export type MaintenanceWorkOrderResponse = Schemas["MaintenanceWorkOrderResponse"];
export type PreventiveScheduleResponse = Schemas["PreventiveScheduleResponse"];
export type RunPreventiveResponse = Schemas["RunPreventiveResponse"];
export type SensorReadingResponse = Schemas["SensorReadingResponse"];
export type ReliabilityResponse = Schemas["ReliabilityResponse"];

export type TraceRouteResponse = Schemas["TraceRouteResponse"];
export type ProductRouteResponse = Schemas["ProductRouteResponse"];
export type TraceUnitSummary = Schemas["TraceUnitSummary"];
export type TraceUnitDetailResponse = Schemas["TraceUnitDetailResponse"];
export type ReceiptResponse = Schemas["ReceiptResponse"];
export type LabelResponse = Schemas["LabelResponse"];
export type ScanResponse = Schemas["ScanResponse"];
export type HoldResponse = Schemas["HoldResponse"];
export type TraceExceptionResponse = Schemas["TraceExceptionResponse"];
export type OverrideResponse = Schemas["OverrideResponse"];
export type DecommissionRecordResponse = Schemas["DecommissionRecordResponse"];
export type ControlTowerResponse = Schemas["ControlTowerResponse"];

export type DefectCodeResponse = Schemas["DefectCodeResponse"];
export type SamplingPlanResponse = Schemas["SamplingPlanResponse"];
export type SampleSizeResponse = Schemas["SampleSizeResponse"];
export type InspectionTemplateResponse = Schemas["InspectionTemplateResponse"];
export type InspectionResponse = Schemas["InspectionResponse"];
export type NcmResponse = Schemas["NcmResponse"];
export type CapaActionResponse = Schemas["CapaActionResponse"];
export type QualityAnalyticsResponse = Schemas["QualityAnalyticsResponse"];

export type CustomerResponse = Schemas["CustomerResponse"];
export type PriceListResponse = Schemas["PriceListResponse"];
export type QuotationResponse = Schemas["QuotationResponse"];
export type SalesOrderResponse = Schemas["SalesOrderResponse"];
export type CustomerExposureResponse = Schemas["CustomerExposureResponse"];
export type DeliveryNoteResponse = Schemas["DeliveryNoteResponse"];
export type SalesInvoiceResponse = Schemas["SalesInvoiceResponse"];
export type CustomerReceiptResponse = Schemas["CustomerReceiptResponse"];
export type ArAgeingResponse = Schemas["ArAgeingResponse"];
export type CustomerStatementResponse = Schemas["CustomerStatementResponse"];
export type ComplaintResponse = Schemas["ComplaintResponse"];

export type FixedAssetResponse = Schemas["FixedAssetResponse"];
export type DepreciationEntryResponse = Schemas["DepreciationEntryResponse"];
export type RunDepreciationResponse = Schemas["RunDepreciationResponse"];

export type ExecutiveDashboardResponse = Schemas["ExecutiveDashboardResponse"];
export type ProcurementReportResponse = Schemas["ProcurementReportResponse"];
export type InventoryReportResponse = Schemas["InventoryReportResponse"];
export type ProductionReportResponse = Schemas["ProductionReportResponse"];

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
