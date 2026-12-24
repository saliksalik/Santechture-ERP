export const SALES_READ_PERMISSIONS: readonly string[] = [
  "sales.customer.manage",
  "sales.quotation.manage",
  "sales.order.manage",
  "sales.credit.release",
  "sales.delivery.manage",
  "sales.invoice.manage",
  "sales.receipt.manage",
  "sales.complaint.manage",
  "finance.gl.read",
  "reporting.read",
];

export const FIXED_ASSET_READ_PERMISSIONS: readonly string[] = ["finance.fixedasset.manage", "finance.gl.read", "reporting.read"];

export function hasAnyPermission(hasPermission: (permission: string) => boolean, permissions: readonly string[]): boolean {
  return permissions.some((permission) => hasPermission(permission));
}
