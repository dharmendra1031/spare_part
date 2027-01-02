using Garage_spare_parts.Models;

namespace Garage_spare_parts.Data;

// Common branch identity for fixed business-report headers. Consolidated reports
// deliberately retain the company identity instead of claiming a physical branch.
internal sealed record ReportHeader(string Name, string Contact, string BranchText, byte[]? Logo)
{
    internal static ReportHeader Create(CompanyProfile? company, Branch? branch,
        string? companyLabel = null, string? branchLabel = null)
    {
        var names = branch is null ? new[] { company?.ArabicName, company?.Name } : new[] { branch.ArabicName, branch.Name };
        var name = string.Join("\n", names.Where(x => !string.IsNullOrWhiteSpace(x)).Distinct());
        if (string.IsNullOrWhiteSpace(name)) name = companyLabel ?? company?.Name ?? "Automotive ERP";
        var contact = string.Join(" · ", (branch is null
            ? new[] { company?.Address, company?.Phone, company?.Email, company?.TaxNumber }
            : new[] { branch.Address, branch.Phone, company?.Email }).Where(x => !string.IsNullOrWhiteSpace(x)));
        var branchText = branchLabel ?? (branch is null ? UiText.Pick("Authorized branches","الفروع المصرح بها")
            : branch.Code + " — " + (UiText.Arabic && !string.IsNullOrWhiteSpace(branch.ArabicName) ? branch.ArabicName : branch.Name));
        return new(name, contact.Length == 0 ? " " : contact, branchText,
            CompanyLogoFiles.ReadPath(branch?.LogoPath) ?? CompanyLogoFiles.Read(company));
    }
}
