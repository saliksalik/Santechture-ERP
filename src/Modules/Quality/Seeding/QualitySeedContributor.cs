using Microsoft.EntityFrameworkCore;
using Santechture.Modules.Quality.Entities;
using Santechture.Shared.Persistence;
using Santechture.Shared.Seeding;

namespace Santechture.Modules.Quality.Seeding;

public sealed class QualitySeedContributor(SantechtureDbContext db) : ISeedContributor
{
    public static readonly Guid DefectSolderId = Guid.Parse("70000000-0000-0000-0000-000000000001");
    public static readonly Guid DefectScratchId = Guid.Parse("70000000-0000-0000-0000-000000000002");
    public static readonly Guid DefectFirmwareId = Guid.Parse("70000000-0000-0000-0000-000000000003");
    public static readonly Guid DefectConnectorId = Guid.Parse("70000000-0000-0000-0000-000000000004");
    public static readonly Guid PlanSmallId = Guid.Parse("70100000-0000-0000-0000-000000000001");
    public static readonly Guid PlanMediumId = Guid.Parse("70100000-0000-0000-0000-000000000002");
    public static readonly Guid PlanLargeId = Guid.Parse("70100000-0000-0000-0000-000000000003");
    public static readonly Guid TemplateTestingId = Guid.Parse("70200000-0000-0000-0000-000000000001");
    public static readonly Guid TemplateAcceptanceId = Guid.Parse("70200000-0000-0000-0000-000000000002");

    public int Order => 80;

    public async Task SeedAsync(CancellationToken cancellationToken)
    {
        var existingDefects = (await db.Set<DefectCode>().Select(code => code.Code).ToListAsync(cancellationToken)).ToHashSet(StringComparer.Ordinal);
        (Guid Id, string Code, string Name, string Category, string Severity)[] defects =
        [
            (DefectSolderId, "DEF-SOLDER", "Cold Solder Joint", "process", "major"),
            (DefectScratchId, "DEF-SCRATCH", "Enclosure Scratch", "cosmetic", "minor"),
            (DefectFirmwareId, "DEF-FW", "Firmware Mismatch", "design", "critical"),
            (DefectConnectorId, "DEF-CONN", "Loose Connector", "installation", "major")
        ];
        foreach (var defect in defects.Where(entry => !existingDefects.Contains(entry.Code)))
        {
            db.Set<DefectCode>().Add(new DefectCode
            {
                Id = defect.Id,
                Code = defect.Code,
                Name = defect.Name,
                Category = defect.Category,
                Severity = defect.Severity,
                IsActive = true
            });
        }

        var existingPlans = (await db.Set<SamplingPlan>().Select(plan => plan.Code).ToListAsync(cancellationToken)).ToHashSet(StringComparer.Ordinal);
        (Guid Id, string Code, string Name, int From, int To, int Sample, int Accept, int Reject)[] plans =
        [
            (PlanSmallId, "SP-A", "Small lot (1-50)", 1, 50, 5, 0, 1),
            (PlanMediumId, "SP-B", "Medium lot (51-200)", 51, 200, 20, 1, 2),
            (PlanLargeId, "SP-C", "Large lot (201-1000)", 201, 1000, 50, 2, 3)
        ];
        foreach (var plan in plans.Where(entry => !existingPlans.Contains(entry.Code)))
        {
            db.Set<SamplingPlan>().Add(new SamplingPlan
            {
                Id = plan.Id,
                Code = plan.Code,
                Name = plan.Name,
                LotSizeFrom = plan.From,
                LotSizeTo = plan.To,
                SampleSize = plan.Sample,
                AcceptNumber = plan.Accept,
                RejectNumber = plan.Reject,
                IsActive = true
            });
        }

        var existingTemplates = (await db.Set<InspectionTemplate>().Select(template => template.Code).ToListAsync(cancellationToken)).ToHashSet(StringComparer.Ordinal);
        if (!existingTemplates.Contains("TPL-TEST"))
        {
            db.Set<InspectionTemplate>().Add(new InspectionTemplate
            {
                Id = TemplateTestingId,
                Code = "TPL-TEST",
                Name = "Stage testing checklist",
                StageCode = "TESTING",
                Description = "Functional verification before a unit may leave the testing stage.",
                IsActive = true,
                Items =
                [
                    new InspectionTemplateItem { Id = Guid.Parse("70200000-0000-0000-0000-000000000011"), Sequence = 1, CheckPoint = "Visual inspection", Required = true },
                    new InspectionTemplateItem { Id = Guid.Parse("70200000-0000-0000-0000-000000000012"), Sequence = 2, CheckPoint = "Power-on self-test", Required = true },
                    new InspectionTemplateItem { Id = Guid.Parse("70200000-0000-0000-0000-000000000013"), Sequence = 3, CheckPoint = "RF / VSWR check", Required = true },
                    new InspectionTemplateItem { Id = Guid.Parse("70200000-0000-0000-0000-000000000014"), Sequence = 4, CheckPoint = "Firmware version verified", Required = true }
                ]
            });
        }

        if (!existingTemplates.Contains("TPL-ACCEPT"))
        {
            db.Set<InspectionTemplate>().Add(new InspectionTemplate
            {
                Id = TemplateAcceptanceId,
                Code = "TPL-ACCEPT",
                Name = "Site acceptance checklist",
                StageCode = "ACCEPTANCE",
                Description = "Acceptance verification before handover to the site.",
                IsActive = true,
                Items =
                [
                    new InspectionTemplateItem { Id = Guid.Parse("70200000-0000-0000-0000-000000000021"), Sequence = 1, CheckPoint = "Serial label verified", Required = true },
                    new InspectionTemplateItem { Id = Guid.Parse("70200000-0000-0000-0000-000000000022"), Sequence = 2, CheckPoint = "Documentation pack complete", Required = true },
                    new InspectionTemplateItem { Id = Guid.Parse("70200000-0000-0000-0000-000000000023"), Sequence = 3, CheckPoint = "Asset tag applied", Required = true }
                ]
            });
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}
