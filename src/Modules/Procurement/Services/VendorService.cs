using Microsoft.EntityFrameworkCore;
using Santechture.Modules.Procurement.Contracts;
using Santechture.Modules.Procurement.Entities;
using Santechture.Shared.Errors;
using Santechture.Shared.Persistence;

namespace Santechture.Modules.Procurement.Services;

public sealed class VendorService(SantechtureDbContext db)
{
    public async Task<List<VendorResponse>> ListAsync(CancellationToken cancellationToken = default)
    {
        var vendors = await db.Set<Vendor>().AsNoTracking().OrderBy(vendor => vendor.Code).Take(500).ToListAsync(cancellationToken);
        return vendors.Select(ToResponse).ToList();
    }

    public async Task<VendorResponse> CreateAsync(CreateVendorRequest request, CancellationToken cancellationToken = default)
    {
        var code = request.Code?.Trim().ToUpperInvariant() ?? string.Empty;
        var name = request.Name?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(code) || code.Length > 40)
        {
            throw AppException.Validation("Vendor code is required and must be 40 characters or fewer.");
        }

        if (string.IsNullOrWhiteSpace(name) || name.Length > 200)
        {
            throw AppException.Validation("Vendor name is required and must be 200 characters or fewer.");
        }

        if (await db.Set<Vendor>().AnyAsync(vendor => vendor.Code == code, cancellationToken))
        {
            throw AppException.Validation($"Vendor '{code}' already exists.");
        }

        var email = ProcurementHelpers.TrimOrNull(request.Email, 320);
        if (email is not null && (!email.Contains('@') || email.Any(char.IsWhiteSpace)))
        {
            throw AppException.Validation("Vendor email address is not valid.");
        }

        var vendor = new Vendor
        {
            Code = code,
            Name = name,
            TaxNumber = ProcurementHelpers.TrimOrNull(request.TaxNumber, 60),
            Category = ProcurementHelpers.TrimOrNull(request.Category, 60),
            Email = email,
            Phone = ProcurementHelpers.TrimOrNull(request.Phone, 40),
            IsActive = true
        };
        db.Set<Vendor>().Add(vendor);
        await db.SaveChangesAsync(cancellationToken);
        return ToResponse(vendor);
    }

    public async Task<VendorResponse> SetBlacklistAsync(Guid id, BlacklistVendorRequest request, CancellationToken cancellationToken = default)
    {
        var vendor = await db.Set<Vendor>().SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
            ?? throw AppException.NotFound("Vendor not found.");
        var reason = ProcurementHelpers.TrimOrNull(request.Reason, 300);
        if (request.IsBlacklisted && reason is null)
        {
            throw AppException.Validation("A reason is required to blacklist a vendor.");
        }

        vendor.IsBlacklisted = request.IsBlacklisted;
        vendor.BlacklistReason = request.IsBlacklisted ? reason : null;
        await db.SaveChangesAsync(cancellationToken);
        return ToResponse(vendor);
    }

    private static VendorResponse ToResponse(Vendor vendor) =>
        new(
            vendor.Id,
            vendor.Code,
            vendor.Name,
            vendor.TaxNumber,
            vendor.Category,
            vendor.Email,
            vendor.Phone,
            vendor.IsBlacklisted,
            vendor.BlacklistReason,
            vendor.IsActive);
}
