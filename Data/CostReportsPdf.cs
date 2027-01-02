using Garage_spare_parts.Models;
namespace Garage_spare_parts.Data;
public static class CostReportsPdf
{
    public static byte[] Valuation(StockValuePage p,CompanyProfile? company,Branch branch,string user)
    {
        if(p.HasNext || p.Rows.Count>1000)throw new ArgumentException("Complete stock valuation required.");
        var rows=p.Rows.Select(r=>new ProductAnalysisRow(r.Code,r.Brand,r.Name,r.Unit,
            PieceQuantityRules.DisplayQuantity(r.Quantity,r.Unit),ProductAnalysisPdf.Money(r.AverageCost),
            r.CostValue.HasValue?ProductAnalysisPdf.Money(r.CostValue):ProductAnalysisPdf.Unknown)).ToList();
        if(rows.Count>0)
            rows.Add(new("","",p.ValueLabel,"","","",ProductAnalysisPdf.Money(p.KnownValue),true));
        var title=UiText.Pick("Current stock valuation","تقييم المخزون الحالي")+
            (p.Search.Length==0?"":" · "+p.Search)+
            (p.UnknownOnly?" · "+UiText.Pick("Unknown cost only","التكلفة المجهولة فقط"):"");
        return ProductAnalysisPdf.Render(title,"","","",
            [UiText.Pick("Serial No.","الرقم التسلسلي"),UiText.Pick("Brand","العلامة التجارية"),UiText.Pick("Part No.","رقم القطعة"),UiText.Get("Unit"),
                UiText.Pick("Quantity","الكمية"),UiText.Pick("Average (KD)","المتوسط (د.ك)"),UiText.Pick("Value (KD)","القيمة (د.ك)")],
            rows,company,branch,user);
    }

    public static byte[] Profit(ProductProfitPage p,CompanyProfile? company,Branch branch,string user)
    {
        if(p.HasNext || p.Rows.Count>1000)throw new ArgumentException("Complete product profit required.");
        var rows=p.Rows.Select(r=>new ProductAnalysisRow(r.Code,r.Brand,r.Name,PieceQuantityRules.DisplayQuantity(r.Quantity,r.Unit)+" "+r.Unit,
            ProductAnalysisPdf.Money(r.Revenue),
            r.Cost.HasValue?ProductAnalysisPdf.Money(r.Cost):ProductAnalysisPdf.Unknown,
            r.Profit.HasValue?ProductAnalysisPdf.Money(r.Profit):ProductAnalysisPdf.Unknown)).ToList();
        if(rows.Count>0)
        {
            if(p.UnknownCount>0)
                rows.Add(new("","",UiText.Pick("Known subtotal","المجموع المعروف"),"",ProductAnalysisPdf.Money(p.KnownRevenueTotal),ProductAnalysisPdf.Money(p.KnownCostTotal),ProductAnalysisPdf.Money(p.KnownProfit),true));
            var quantities=p.Rows.GroupBy(r=>r.Unit).Select(g=>new{Unit=g.Key,Qty=g.Sum(x=>x.Quantity)}).ToList();
            if(quantities.Count>1)
                foreach(var qty in quantities)
                    rows.Add(new("","",UiText.Pick("Total by unit","الإجمالي حسب الوحدة"),PieceQuantityRules.DisplayQuantity(qty.Qty,qty.Unit)+" "+qty.Unit,"","","",true));
            rows.Add(new("","",UiText.Pick("Grand total","الإجمالي الكلي"),quantities.Count==1?PieceQuantityRules.DisplayQuantity(quantities[0].Qty,quantities[0].Unit)+" "+quantities[0].Unit:"",ProductAnalysisPdf.Money(p.RevenueTotal),
                p.UnknownCount>0?ProductAnalysisPdf.Unknown:ProductAnalysisPdf.Money(p.KnownCostTotal),
                p.UnknownCount>0?ProductAnalysisPdf.Unknown:ProductAnalysisPdf.Money(p.KnownProfit),true));
        }
        return ProductAnalysisPdf.Render(UiText.Pick("Product gross profit · Details","إجمالي ربح الصنف · التفاصيل"),ReportPeriod.Range(p.From,p.To),
            UiText.Pick("Net sales (KD)","صافي المبيعات (د.ك)")+": "+p.RevenueTotal.ToString("N3")+" | "+
            UiText.Pick("Known profit (KD)","الربح المعروف (د.ك)")+": "+p.KnownProfit.ToString("N3")+" | "+
            UiText.Pick("Unknown products","أصناف مجهولة التكلفة")+": "+p.UnknownCount,p.Scope,
            [UiText.Pick("Serial No.","الرقم التسلسلي"),UiText.Pick("Brand","العلامة التجارية"),UiText.Pick("Part No.","رقم القطعة"),UiText.Pick("Qty / Unit","الكمية / الوحدة"),
                UiText.Pick("Net sales (KD)","صافي المبيعات (د.ك)"),UiText.Pick("Cost (KD)","التكلفة (د.ك)"),UiText.Pick("Gross profit (KD)","إجمالي الربح (د.ك)")],
            rows,company,branch,user);
    }
}
