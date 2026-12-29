using Garage_spare_parts.Models;
namespace Garage_spare_parts.Data;

public static class PartOneReportsPdf
{
    public static byte[] Comparison(PriceComparisonPage p,CompanyProfile? company,Branch branch,string user)
    {
        if(p.HasNext || p.Rows.Count>1000 || !p.ProductId.HasValue) throw new ArgumentException("Complete product quotation comparison required.");
        return SeparatedReportPdf.Render(ReportLayout.SupplierPriceComparisonA4,p.Title,ReportPeriod.Range(p.From,p.To),
            UiText.Pick("Quotations","العروض")+": "+p.Rows.Count,"",
            [UiText.Pick("Quotation","عرض السعر"),UiText.Get("Supplier"),UiText.Get("Date"),UiText.Pick("Valid until","صالح حتى"),UiText.Get("Status"),UiText.Pick("SKU","رمز الصنف"),UiText.Get("Product"),UiText.Get("Unit"),UiText.Pick("Qty","الكمية"),UiText.Pick("Rate (KD)","السعر (د.ك)"),UiText.Pick("Discount (KD)","الخصم (د.ك)"),UiText.Pick("Net rate (KD)","السعر الصافي (د.ك)"),UiText.Pick("VAT (KD)","الضريبة (د.ك)"),UiText.Pick("Total (KD)","الإجمالي (د.ك)")],
            
            p.Rows.Select(r=>new object?[]{r.Number,r.SupplierName,r.DocumentDate.ToString("dd-MM-yyyy"),r.ValidUntil?.ToString("dd-MM-yyyy"),r.StatusAt(p.Today),r.ProductCode,r.ProductName,r.UnitCode,r.Quantity,r.Rate,r.Discount,r.NetRate,r.TaxAmount,r.Total}),company,branch,user);
    }
    public static byte[] Movement(ProductMovementReportPage p,CompanyProfile? company,Branch branch,string user)
    {
        if(p.HasNext || p.Rows.Count>1000) throw new ArgumentException("Complete movement report required.");
        var rows=p.Rows.Select(r=>new ProductAnalysisRow(r.Code,r.Brand,r.Name,r.DisplayUnit,
            PieceQuantityRules.DisplayQuantity(r.Sold,r.DisplayUnit),PieceQuantityRules.DisplayQuantity(r.Returned,r.DisplayUnit),
            PieceQuantityRules.DisplayQuantity(r.Net,r.DisplayUnit))).ToList();
        foreach(var t in p.Totals)
            rows.Add(new("","",UiText.Pick("Total by unit","الإجمالي حسب الوحدة"),t.Unit,PieceQuantityRules.DisplayQuantity(t.Sold,t.Unit),
                PieceQuantityRules.DisplayQuantity(t.Returned,t.Unit),PieceQuantityRules.DisplayQuantity(t.Net,t.Unit),true));
        return ProductAnalysisPdf.Render(p.Title,ReportPeriod.Range(p.From,p.To)+" | "+(p.Unit.Length==0?UiText.Get("All"):p.Unit),
            UiText.Pick("Product / unit groups","مجموعات الصنف / الوحدة")+": "+p.Rows.Count,p.Scope,
            [UiText.Pick("Serial No.","الرقم التسلسلي"),UiText.Pick("Brand","العلامة التجارية"),UiText.Pick("Part No.","رقم القطعة"),UiText.Get("Unit"),
                UiText.Pick("Sold qty","الكمية المباعة"),UiText.Pick("Returned qty","الكمية المرتجعة"),UiText.Pick("Net qty","صافي الكمية")],
            rows,company,branch,user);
    }
}
