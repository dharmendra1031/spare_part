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
        header["CompanyName"]=branch.Name;
        header["CompanyArabic"]=branch.ArabicName??"";
        header["BranchName"]=branch.Name;
        header["BranchCode"]=branch.Code;
        header["CustomerCode"]=h.CustomerCode??"";
        header["InvoicePosNo"]=h.InvoicePosNo??"";
        header["CustomerAddress"]=h.CustomerAddress??"";
        header["BranchAddress"]=branch.Address??"";
        header["BranchPhone"]=branch.Phone??"";
        header["CustomerName"]=h.CustomerName??"";
        header["CustomerMobile"]=h.CustomerMobile??"";
        header["OriginalInvoice"]=Display(h.InvoiceNumber);
        header["TransactionNo"]=h.Number;
        header["TransactionDate"]=h.PostedUtc.AddHours(3);
        header["PrintedOn"]=DateTime.UtcNow.AddHours(3);
        header["StockVoucher"]=Display(h.StockNumber);
        header["PaymentMethod"]=h.Charge==0?"No payment / بدون دفع":Display(h.PaymentCode);
        header["CreatedBy"]=Display(h.CreatedBy);
        header["PrintedBy"]=user;
        header["TotalCharge"]=h.Charge;
        header["TotalQuantity"]=detail.Lines.Sum(l=>l.Quantity);
        header["WordsEn"]=DinarWords.Format(h.Charge,false);
        header["WordsAr"]=DinarWords.Format(h.Charge,true);
        header["Note"]=Display(h.Note);
        header.Table.Rows.Add(header);
        using var report=FixedRdlc.Bind(layout,data);
        return report.Render("PDF");
    }
}
