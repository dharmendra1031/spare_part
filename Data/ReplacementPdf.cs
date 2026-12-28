using Garage_spare_parts.Models;
namespace Garage_spare_parts.Data;

public static class ReplacementPdf
{
    public static byte[] Render(ReplacementDetail detail,CompanyProfile? company,Branch branch,string user)
    {
        string T(string en,string ar)=>UiText.Pick(en,ar);
        var h=detail.Header;
        return SeparatedReportPdf.Render(ReportLayout.BatteryReplacementA4,
            T("BATTERY REPLACEMENT INVOICE","فاتورة استبدال البطارية"),
            h.Number+" | "+h.PostedUtc.AddHours(3).ToString("dd-MM-yyyy HH:mm")+" | "+T("Original invoice","الفاتورة الأصلية")+": "+(h.InvoiceNumber??"—")+" | "+(h.CustomerName??"—")+" "+(h.CustomerMobile??""),
            T("Total charge (KD)","إجمالي رسوم الاستبدال (د.ك)")+": "+h.Charge.ToString("N3")+" | "+(h.PaymentCode??T("No payment","بدون دفع")),
            T("Defective battery received; replacement issued.","تم استلام البطارية التالفة وتسليم البطارية البديلة.")+" "+(h.Note??""),
            [T("Old brand","العلامة القديمة"),T("Old part / serial","القطعة / التسلسلي القديم"),
                T("New brand","العلامة الجديدة"),T("New part / serial","القطعة / التسلسلي الجديد"),
                T("Reason","السبب"),T("Qty","الكمية"),T("Charge (KD)","المبلغ (د.ك)")],
            detail.Lines.Select(l=>new object?[]{l.OldBrand,l.OldPart+"\n"+l.OldSerial,l.NewBrand,l.NewPart+"\n"+l.NewSerial,ReplacementText.Reason(l.Reason),l.Quantity,l.Charge}),
            company,branch,user,
            string.Join(" / ",new[]{company?.Name,company?.ArabicName}.Where(x=>!string.IsNullOrWhiteSpace(x)).Distinct()),
            string.Join(" | ",new[]{branch.Name,branch.ArabicName,branch.Address,branch.Phone}.Where(x=>!string.IsNullOrWhiteSpace(x)).Distinct()));
    }
}
