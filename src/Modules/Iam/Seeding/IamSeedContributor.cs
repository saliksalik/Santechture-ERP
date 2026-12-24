using Microsoft.EntityFrameworkCore;
using Santechture.Modules.Iam.Entities;
using Santechture.Modules.Iam.Security;
using Santechture.Modules.Iam.Services;
using Santechture.Shared.Persistence;
using Santechture.Shared.Seeding;

namespace Santechture.Modules.Iam.Seeding;

public sealed class IamSeedContributor(SantechtureDbContext db, IPasswordHasher hasher) : ISeedContributor
{
    public const string DefaultAdminEmail = "admin@santechture.local";
    public const string DefaultAdminPassword = "Santechture#Admin2026";

    public static readonly Guid AdminUserId = Guid.Parse("30000000-0000-0000-0000-000000000001");
    public static readonly Guid AdminRoleId = Guid.Parse("20000000-0000-0000-0000-000000000001");
    public const string DemoDeviceApiKey = "serp-demo-device-key-2026";
    public static readonly Guid DemoDeviceApiKeyId = Guid.Parse("80000000-0000-0000-0000-000000000001");

    public static readonly (Guid Id, string Key, string Description)[] Permissions =
    [
        (Guid.Parse("10000000-0000-0000-0000-000000000001"), "iam.user.manage", "Create, update and disable users; assign roles"),
        (Guid.Parse("10000000-0000-0000-0000-000000000002"), "iam.role.manage", "Create roles and manage their permissions"),
        (Guid.Parse("10000000-0000-0000-0000-000000000003"), "iam.session.read", "View active sessions"),
        (Guid.Parse("10000000-0000-0000-0000-000000000004"), "iam.session.revoke", "Force logout a user session"),
        (Guid.Parse("10000000-0000-0000-0000-000000000005"), "iam.apikey.manage", "Create, rotate and revoke device API keys"),
        (Guid.Parse("10000000-0000-0000-0000-000000000006"), "audit.read", "Search the audit trail"),
        (Guid.Parse("10000000-0000-0000-0000-000000000007"), "audit.verify", "Verify the audit hash chain"),
        (Guid.Parse("10000000-0000-0000-0000-000000000008"), "workflow.definition.manage", "Manage workflow definitions"),
        (Guid.Parse("10000000-0000-0000-0000-000000000009"), "workflow.task.read", "View own approval tasks"),
        (Guid.Parse("10000000-0000-0000-0000-000000000010"), "workflow.task.act", "Approve, reject, return or delegate tasks"),
        (Guid.Parse("10000000-0000-0000-0000-000000000011"), "procurement.vendor.manage", "Create and manage vendors"),
        (Guid.Parse("10000000-0000-0000-0000-000000000012"), "procurement.po.create", "Create purchase orders"),
        (Guid.Parse("10000000-0000-0000-0000-000000000013"), "procurement.grn.post", "Post goods receipts"),
        (Guid.Parse("10000000-0000-0000-0000-000000000014"), "finance.payment.propose", "Propose payments"),
        (Guid.Parse("10000000-0000-0000-0000-000000000015"), "procurement.vendor.read", "View vendor master"),
        (Guid.Parse("10000000-0000-0000-0000-000000000016"), "procurement.pr.create", "Create, submit and convert purchase requisitions"),
        (Guid.Parse("10000000-0000-0000-0000-000000000017"), "procurement.po.confirm", "Confirm approved purchase orders after the pre-audit gate"),
        (Guid.Parse("10000000-0000-0000-0000-000000000018"), "procurement.invoice.capture", "Capture vendor invoices and run three-way match"),
        (Guid.Parse("10000000-0000-0000-0000-000000000019"), "procurement.invoice.release", "Release held or blocked vendor invoices with a variance reason"),
        (Guid.Parse("10000000-0000-0000-0000-000000000020"), "inventory.master.manage", "Manage items, warehouses, stores and bins"),
        (Guid.Parse("10000000-0000-0000-0000-000000000021"), "inventory.stock.read", "View stock on-hand, ledger and alerts"),
        (Guid.Parse("10000000-0000-0000-0000-000000000022"), "inventory.stock.issue", "Issue stock using FIFO/FEFO and change stock status"),
        (Guid.Parse("10000000-0000-0000-0000-000000000023"), "inventory.transfer.create", "Create stock transfer requests"),
        (Guid.Parse("10000000-0000-0000-0000-000000000024"), "inventory.transfer.approve", "Approve and post stock transfer requests"),
        (Guid.Parse("10000000-0000-0000-0000-000000000025"), "inventory.count.manage", "Create and record cycle counts"),
        (Guid.Parse("10000000-0000-0000-0000-000000000026"), "inventory.count.approve", "Approve cycle count adjustments"),
        (Guid.Parse("10000000-0000-0000-0000-000000000027"), "finance.coa.manage", "Manage chart of accounts and tax rules"),
        (Guid.Parse("10000000-0000-0000-0000-000000000028"), "finance.period.manage", "Close and reopen fiscal periods"),
        (Guid.Parse("10000000-0000-0000-0000-000000000029"), "finance.budget.manage", "Manage budgets per cost centre and account"),
        (Guid.Parse("10000000-0000-0000-0000-000000000030"), "finance.gl.read", "View journals, trial balance, budgets and reconciliation"),
        (Guid.Parse("10000000-0000-0000-0000-000000000031"), "finance.payment.approve", "Confirm approved payment proposals and record payments"),
        (Guid.Parse("10000000-0000-0000-0000-000000000032"), "production.bom.manage", "Manage BOMs, routings and work centres"),
        (Guid.Parse("10000000-0000-0000-0000-000000000033"), "production.order.read", "View production orders, MRP, costing and OEE"),
        (Guid.Parse("10000000-0000-0000-0000-000000000034"), "production.order.manage", "Create, release, run and close production orders"),
        (Guid.Parse("10000000-0000-0000-0000-000000000035"), "maintenance.asset.manage", "Manage asset hierarchy, thresholds and preventive schedules"),
        (Guid.Parse("10000000-0000-0000-0000-000000000036"), "maintenance.workorder.read", "View maintenance work orders, reliability and machine health"),
        (Guid.Parse("10000000-0000-0000-0000-000000000037"), "maintenance.workorder.manage", "Create, run and close maintenance work orders; issue spare parts"),
        (Guid.Parse("10000000-0000-0000-0000-000000000038"), "trace.master.manage", "Manage trace routes, product routes and trace masters"),
        (Guid.Parse("10000000-0000-0000-0000-000000000039"), "trace.receipt.post", "Post supplier carton receipts into Track & Trace"),
        (Guid.Parse("10000000-0000-0000-0000-000000000040"), "trace.label.print", "Print and reprint serial labels and QR codes"),
        (Guid.Parse("10000000-0000-0000-0000-000000000041"), "trace.unit.read", "View trace units, genealogy and decommission register"),
        (Guid.Parse("10000000-0000-0000-0000-000000000042"), "trace.tower.read", "View the trace control tower and stage reconciliation"),
        (Guid.Parse("10000000-0000-0000-0000-000000000043"), "trace.scan.write", "Post scan events as a device or operator"),
        (Guid.Parse("10000000-0000-0000-0000-000000000044"), "trace.override.request", "Request MFA-verified scan overrides with a second approver"),
        (Guid.Parse("10000000-0000-0000-0000-000000000045"), "trace.hold.release", "Place and release trace holds"),
        (Guid.Parse("10000000-0000-0000-0000-000000000046"), "trace.decommission.approve", "Approve and record unit decommissioning"),
        (Guid.Parse("10000000-0000-0000-0000-000000000047"), "quality.master.manage", "Manage defect codes, sampling plans and inspection templates"),
        (Guid.Parse("10000000-0000-0000-0000-000000000048"), "quality.inspection.record", "Record inspections and QC dispositions"),
        (Guid.Parse("10000000-0000-0000-0000-000000000049"), "quality.ncm.manage", "Manage non-conformance reports and CAPA actions"),
        (Guid.Parse("10000000-0000-0000-0000-000000000050"), "quality.analytics.read", "View quality pareto and analytics"),
        (Guid.Parse("10000000-0000-0000-0000-000000000051"), "sales.customer.manage", "Manage customers and price lists"),
        (Guid.Parse("10000000-0000-0000-0000-000000000052"), "sales.quotation.manage", "Create quotations and convert them to sales orders"),
        (Guid.Parse("10000000-0000-0000-0000-000000000053"), "sales.order.manage", "Manage sales orders and dispatch delivery notes"),
        (Guid.Parse("10000000-0000-0000-0000-000000000054"), "sales.credit.release", "Release credit-held sales orders on behalf of finance"),
        (Guid.Parse("10000000-0000-0000-0000-000000000055"), "sales.delivery.manage", "Dispatch delivery notes with FIFO batch allocation"),
        (Guid.Parse("10000000-0000-0000-0000-000000000056"), "sales.invoice.manage", "Generate and post sales invoices with tax rules"),
        (Guid.Parse("10000000-0000-0000-0000-000000000057"), "sales.receipt.manage", "Record customer receipts and allocate against invoices"),
        (Guid.Parse("10000000-0000-0000-0000-000000000058"), "sales.complaint.manage", "Log and resolve customer complaints"),
        (Guid.Parse("10000000-0000-0000-0000-000000000059"), "finance.fixedasset.manage", "Manage fixed assets, depreciation runs and disposals"),
        (Guid.Parse("10000000-0000-0000-0000-000000000060"), "reporting.read", "View executive dashboards and operational reports"),
        (Guid.Parse("10000000-0000-0000-0000-000000000061"), "reporting.refresh", "Refresh the executive reporting snapshot")
    ];

    public static readonly (string PermissionA, string PermissionB, string Description)[] SodRules =
    [
        ("procurement.vendor.manage", "finance.payment.propose", "A user cannot manage vendors and propose payments to them"),
        ("procurement.po.create", "procurement.grn.post", "A user cannot create purchase orders and post goods receipts"),
        ("procurement.po.create", "finance.payment.propose", "A user cannot create purchase orders and propose their payment"),
        ("procurement.invoice.capture", "finance.payment.approve", "A user cannot capture vendor invoices and approve their payment"),
        ("inventory.transfer.create", "inventory.transfer.approve", "A user cannot request and approve the same stock transfer")
    ];

    public int Order => 10;

    public async Task SeedAsync(CancellationToken cancellationToken)
    {
        var existingKeys = (await db.Set<Permission>().Select(p => p.Key).ToListAsync(cancellationToken)).ToHashSet();
        foreach (var permission in Permissions)
        {
            if (!existingKeys.Contains(permission.Key))
            {
                db.Set<Permission>().Add(new Permission
                {
                    Id = permission.Id,
                    Key = permission.Key,
                    Description = permission.Description
                });
            }
        }

        var roleExists = await db.Set<Role>().AnyAsync(r => r.Id == AdminRoleId, cancellationToken);
        if (!roleExists)
        {
            db.Set<Role>().Add(new Role
            {
                Id = AdminRoleId,
                Name = "Administrator",
                Description = "Full platform access"
            });
        }

        var grantedPermissionIds = (await db.Set<RolePermission>()
            .Where(rp => rp.RoleId == AdminRoleId)
            .Select(rp => rp.PermissionId)
            .ToListAsync(cancellationToken)).ToHashSet();
        foreach (var permission in Permissions)
        {
            if (!grantedPermissionIds.Contains(permission.Id))
            {
                db.Set<RolePermission>().Add(new RolePermission { RoleId = AdminRoleId, PermissionId = permission.Id });
            }
        }

        var adminEmail = User.NormalizeEmail(DefaultAdminEmail);
        var adminExists = await db.Set<User>().AnyAsync(u => u.Id == AdminUserId, cancellationToken);
        if (!adminExists)
        {
            var now = DateTimeOffset.UtcNow;
            db.Set<User>().Add(new User
            {
                Id = AdminUserId,
                Email = adminEmail,
                FullName = "System Administrator",
                PasswordHash = hasher.Hash(DefaultAdminPassword),
                PasswordChangedAt = now,
                MustChangePassword = false,
                IsActive = true
            });
        }

        var hasAdminRole = await db.Set<UserRole>()
            .AnyAsync(ur => ur.UserId == AdminUserId && ur.RoleId == AdminRoleId, cancellationToken);
        if (!hasAdminRole)
        {
            db.Set<UserRole>().Add(new UserRole { UserId = AdminUserId, RoleId = AdminRoleId });
        }

        var existingSodPairs = (await db.Set<SodRule>()
            .Select(r => new { r.PermissionA, r.PermissionB })
            .ToListAsync(cancellationToken))
            .Select(r => $"{r.PermissionA}|{r.PermissionB}")
            .ToHashSet();
        foreach (var rule in SodRules)
        {
            if (!existingSodPairs.Contains($"{rule.PermissionA}|{rule.PermissionB}"))
            {
                db.Set<SodRule>().Add(new SodRule
                {
                    PermissionA = rule.PermissionA,
                    PermissionB = rule.PermissionB,
                    Description = rule.Description
                });
            }
        }

        const string demoScopes = "[\"mes.postback\",\"maintenance.sensor\",\"trace.scan.write\"]";
        var demoKey = await db.Set<ApiKey>().SingleOrDefaultAsync(key => key.Id == DemoDeviceApiKeyId, cancellationToken);
        if (demoKey is null)
        {
            db.Set<ApiKey>().Add(new ApiKey
            {
                Id = DemoDeviceApiKeyId,
                Name = "MES & Sensor Gateway (demo)",
                KeyHash = ApiKeyService.HashKey(DemoDeviceApiKey),
                Scopes = demoScopes
            });
        }
        else if (!demoKey.Scopes.Contains("trace.scan.write", StringComparison.OrdinalIgnoreCase))
        {
            demoKey.Scopes = demoScopes;
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}
