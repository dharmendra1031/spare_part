"""Synthetic OCR contract tests; no real customer bills in repository."""
import importlib.util
from pathlib import Path
import sys
from decimal import Decimal

spec=importlib.util.spec_from_file_location("purchase_ocr",Path(__file__).with_name("PurchaseInvoiceOcr.py"))
ocr=importlib.util.module_from_spec(spec)
sys.modules[spec.name]=ocr
spec.loader.exec_module(ocr)

def box(text,x,y,score=1):
    return ocr.Box(text,score,x,y,20)

def fixture(combined=False):
    boxes=[box("EXAMPLE SUPPLIER CO.",250,35),box("Invoice No.",700,80),box("501",830,80),
           box("Date",700,110),box("30-12-2026",830,110),box("Credit Invoice",300,80),
           box("Sl.No",70,160),box("Qty.",710,160),box("Rate",830,160),box("Amount",970,160)]
    if combined:
        boxes+=[box("Description of Goods",360,160),box("per",890,160)]
        for i,(part,qty,rate,amount) in enumerate([("ABC-123",2,"5.500","11.000"),("DEF-456",1,"3.000","3.000")]):
            y=200+70*i
            boxes += [box(str(i+1),70,y),box("SAMPLE BRAND ITEM "+part,320,y),box(str(qty)+" Pcs",710,y),
                      box(rate,830,y),box("Pcs",890,y),box(amount,970,y),
                      box("١",70,y+30),box("وصف عربي",320,y+30),box(str(qty)+" Pcs",710,y+30),
                      box(rate,830,y+30),box(amount,970,y+30)]
        boxes += [box("End of List",450,360),box("Total",550,400),box("3 Pcs",710,400),box("KWD 14.000",970,400)]
    else:
        boxes += [box("Part No.",180,160),box("Part Name",380,160),box("Brand",595,160)]
        for i,(part,qty,rate,amount) in enumerate([("ABC-123",2,"5.500","11.000"),("DEF-456",1,"3.000","3.000")]):
            y=200+35*i
            boxes += [box(str(i+1),70,y),box(part,180,y),box("Sample item",380,y),box("BRAND A",595,y),
                      box(str(qty),710,y),box(rate,830,y),box(amount,970,y)]
        boxes += [box("Total Qty.",100,400),box("3",170,400),box("Net Amount",800,400),box("14.000",970,400)]
    return boxes

for combined in (False,True):
    result=ocr.parse(fixture(combined))
    assert result["invoiceNumber"]=="501",result
    assert result["invoiceDate"]=="2026-12-30",result
    assert result["printedTotal"]=="14.000",result
    assert result["printedQuantity"]=="3",result
    assert [row["partNumber"] for row in result["rows"]]==["ABC-123","DEF-456"],result
    assert sum(Decimal(row["amount"]) for row in result["rows"])==Decimal("14.000"),result
    assert not result["warnings"],result

# Camera tilt: the same printed row can be 30+ pixels apart in raw Y.
tilted=[ocr.Box(b.text,b.score,b.x,b.y-0.055*(b.x-500),b.h,-0.055) for b in fixture(True)]
tilted.append(ocr.Box("IVVIO",0.65,830,80-0.055*(830-500)+9,20,-0.055))
result=ocr.parse(tilted)
assert result["invoiceNumber"]=="501",result
assert [r["partNumber"] for r in result["rows"]]==["ABC-123","DEF-456"],result
assert result["printedTotal"]=="14.000",result

wrong=fixture()
wrong=[b if b.text!="14.000" else box("15.000",b.x,b.y) for b in wrong]
assert any("differ" in w for w in ocr.parse(wrong)["warnings"])
assert ocr.parse([box("Not an invoice table",100,100)])["rows"]==[]
print("PASS: both table layouts, bilingual duplicates, printed totals, missing table and mismatch.")

if "--engine" in sys.argv:
    import tempfile
    from PIL import Image,ImageDraw,ImageFont
    with tempfile.TemporaryDirectory() as directory:
        img=Image.new("RGB",(1500,1000),"white")
        draw=ImageDraw.Draw(img)
        fonts=[Path("C:/Windows/Fonts/arial.ttf"),Path("/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf")]
        font=ImageFont.truetype(str(next(f for f in fonts if f.exists())),30)
        for value,x,y in [
            ("EXAMPLE SUPPLIER COMPANY",150,50),("CREDIT INVOICE",150,110),
            ("Invoice No.",850,110),("501",1190,110),("Date",850,155),("30-12-2026",1190,155),
            ("Sl.No",50,280),("Part No.",180,280),("Part Name",430,280),("Brand",800,280),("Qty.",1010,280),("Rate",1120,280),("Amount",1320,280),
            ("1",80,350),("ABC-123",180,350),("Example item",430,350),("DEMO",800,350),("2",1010,350),("5.500",1120,350),("11.000",1320,350),
            ("Total Qty.",50,600),("2",250,600),("Net Amount",1080,600),("11.000",1320,600)
        ]:
            draw.text((x,y),value,font=font,fill="black")
        file=Path(directory)/"invoice.pdf"
        img.save(file,"PDF",resolution=180)
        result=ocr.extract(file,1)
        assert len(result["rows"])==1,result
        assert result["rows"][0]["partNumber"]=="ABC-123",result
        assert Decimal(result["printedTotal"])==11,result
        assert result["rows"][0]["quantity"]=="2",result
        print("PASS: actual offline AI + PDF rendering on synthetic invoice.")
