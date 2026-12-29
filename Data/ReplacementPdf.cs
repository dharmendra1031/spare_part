using System.Data;
using Garage_spare_parts.Models;

namespace Garage_spare_parts.Data;

// Dedicated fixed portrait RDLC and typed design-time dataset. No changes to replacement posting.
public static class ReplacementPdf
{
    public static byte[] Render(ReplacementDetail detail,CompanyProfile? company,Branch branch,string user)
    {
        const string prefix="Garage_spare_parts.Reports.BatteryReplacementA4";
        var assembly=typeof(ReplacementPdf).Assembly;
        using var schema=assembly.GetManifestResourceStream(prefix+"DataSet.xsd")
            ??throw new InvalidOperationException("Replacement dataset missing.");
        using var layout=assembly.GetManifestResourceStream(prefix+".rdlc")
            ??throw new InvalidOperationException("Replacement RDLC missing.");
        using var data=new DataSet();
        data.ReadXmlSchema(schema);
        static string Display(string? value)=>string.IsNullOrWhiteSpace(value)?"—":value;
        static string Two(string? a,string? b)=>string.Join("\n",new[]{a,b}.Where(x=>!string.IsNullOrWhiteSpace(x)).Distinct());
        static string PartSerial(string part,string? serial)=>string.IsNullOrWhiteSpace(serial)?Display(part):Display(part)+"\nS/N: "+serial;
        var lines=data.Tables["ReplacementLines"]!;
        for(var i=0;i<detail.Lines.Count;i++)
        {
            var l=detail.Lines[i];
            lines.Rows.Add(i+1,Display(l.OldBrand),PartSerial(l.OldPart,l.OldSerial),
                Display(l.NewBrand),PartSerial(l.NewPart,l.NewSerial),l.Quantity,ReplacementText.Reason(l.Reason),l.Charge);
        }
        var h=detail.Header;
        var header=data.Tables["ReplacementHeader"]!.NewRow();
        header["CompanyName"]=string.IsNullOrWhiteSpace(company?.Name)?branch.Name:company.Name;
        header["CompanyArabic"]=string.IsNullOrWhiteSpace(company?.ArabicName)?branch.ArabicName??"":company.ArabicName;
        header["BranchName"]=branch.Code+" — "+Two(branch.Name,branch.ArabicName);
        header["BranchAddress"]=branch.Address??company?.Address??"";
        header["BranchPhone"]=branch.Phone??company?.Phone??"";
        header["CustomerName"]=Display(h.CustomerName);
        header["CustomerMobile"]=Display(h.CustomerMobile);
        header["OriginalInvoice"]=Display(h.InvoiceNumber);
        header["TransactionNo"]=h.Number;
        header["TransactionDate"]=h.PostedUtc.AddHours(3);
        header["PrintedOn"]=DateTime.UtcNow.AddHours(3);
        header["StockVoucher"]=Display(h.StockNumber);
        header["PaymentMethod"]=h.Charge==0?"No payment / بدون دفع":Display(h.PaymentCode);
        header["CreatedBy"]=Display(h.CreatedBy);
        header["PrintedBy"]=user;
        header["TotalCharge"]=h.Charge;
        header["WordsEn"]=DinarWords.Format(h.Charge,false);
        header["WordsAr"]=DinarWords.Format(h.Charge,true);
        header["Note"]=Display(h.Note);
        header.Table.Rows.Add(header);
        using var report=FixedRdlc.Bind(layout,data);
        return report.Render("PDF");
    }
}
