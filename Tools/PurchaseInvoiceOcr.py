"""Local invoice OCR: one image/PDF page, no API, no saved invoice data."""
import json
import re
import sys
from dataclasses import dataclass
from datetime import datetime
from decimal import Decimal, InvalidOperation
from pathlib import Path

DIGITS = str.maketrans("٠١٢٣٤٥٦٧٨٩۰۱۲۳۴۵۶۷۸۹٫٬", "01234567890123456789.,")
MONEY = re.compile(r"^(?:KWD|KD)?\s*(\d+(?:,\d{3})*(?:\.\d{1,3})?)$", re.I)
QUANTITY = re.compile(r"^(\d+(?:\.\d{1,3})?)\s*(?:PCS?|EA|NOS?|KG|LTR|BOX|SET)?$", re.I)
DATE = re.compile(r"\b\d{1,2}[-/]\d{1,2}[-/]\d{4}\b")


@dataclass
class Box:
    text: str
    score: float
    x: float
    y: float
    h: float
    slope: float = 0.0


def key(text):
    return re.sub(r"[^a-z0-9]", "", text.lower())


def number(text, quantity=False):
    match = (QUANTITY if quantity else MONEY).fullmatch(text.translate(DIGITS).strip())
    if not match:
        return None
    try:
        result = Decimal(match.group(1).replace(",", ""))
        return result if 0 <= result <= Decimal("999999999999") else None
    except InvalidOperation:
        return None


def row_distance(a, b):
    # A phone camera can tilt or bend the paper: OCR already gives each text box's
    # baseline angle. Interpolate the two angles instead of assuming equal raw Y.
    slope=(max(-0.25,min(0.25,a.slope)) + max(-0.25,min(0.25,b.slope)))/2
    return abs(b.y-a.y-slope*(b.x-a.x))


def parse(boxes):
    """Use column positions from the printed headings, not supplier-specific templates."""
    boxes = sorted(boxes, key=lambda b: (b.y, b.x))

    def heading(names, near=None, before=None):
        return next((b for b in boxes if key(b.text) in names and
                     (near is None or row_distance(near,b) <= max(near.h, b.h) * 1.4) and
                     (before is None or b.x < before)), None)

    qty = rate = amount = None
    for candidate in boxes:
        if key(candidate.text) not in {"qty", "quantity"}:
            continue
        r = heading({"uprice", "unitprice", "rate", "price", "unitcost"}, candidate)
        a = heading({"amount", "amountkd", "totalamount", "lineamount", "total"}, candidate)
        if r and a and candidate.x < r.x < a.x:
            qty, rate, amount = candidate, r, a
            break
    if qty is None:
        return {"rows": [], "headerTexts": [], "warnings": ["No supported item table found. Try a clearer, upright scan."]}

    part = heading({"partno", "partnumber", "itemcode", "productcode"}, qty, qty.x)
    description = heading({"partname", "descriptionofgoods", "description", "itemname", "productname"}, qty, qty.x)
    brand = heading({"brand", "make"}, qty, qty.x)
    serial = heading({"sl", "slno", "sno", "sino", "slno", "no"}, qty, qty.x)
    head_y = max(qty.y, rate.y, amount.y)
    top = [b for b in boxes if b.y < head_y - qty.h]
    footer = [b for b in boxes if b.y > head_y + qty.h and key(b.text) in
              {"totalqty", "totalquantity", "totalamount", "netamount", "grandtotal", "total", "endoflist"}]
    end_y = min((b.y for b in footer), default=float("inf"))

    def nearby(anchor, candidates, low, high):
        return [b for b in candidates if low < b.x < high and
                row_distance(anchor,b) <= max(12, min(b.h, anchor.h) * 0.65)]

    def value_at(anchor, candidates, low, high, quantity=False):
        valid = [(b, number(b.text, quantity)) for b in nearby(anchor, candidates, low, high)]
        valid = [(b, val) for b, val in valid if val is not None]
        return min(valid, key=lambda pair: row_distance(anchor,pair[0]), default=(None, None))

    def text_at(anchor, candidates, low, high):
        cells = sorted(nearby(anchor, candidates, low, high), key=lambda b: b.x)
        return " ".join(b.text for b in cells), min((b.score for b in cells), default=0)

    body = [b for b in boxes if head_y + qty.h * 0.55 < b.y < end_y - qty.h * 0.4]
    qty_left = (qty.x + (brand or description or part or serial or qty).x) / 2
    qty_right = (qty.x + rate.x) / 2
    # "per" column may sit between rate and amount; its strings are not numeric.
    rate_right = (rate.x + amount.x) / 2
    rows = []
    for b in body:
        total = number(b.text)
        if b.x < rate_right or total is None or total <= 0:
            continue
        qb, quantity = value_at(b, body, qty_left, qty_right, True)
        rb, price = value_at(b, body, qty_right, rate_right)
        if quantity is None or price is None or quantity <= 0 or price <= 0:
            continue

        brand_text = ""
        part_text = ""
        desc = ""
        scores = [b.score, qb.score, rb.score]
        if part:
            lower = (serial.x + part.x) / 2 if serial else part.x - 100
            upper = (part.x + (description or brand or qty).x) / 2
            part_text, score = text_at(b, body, lower, upper)
            scores.append(score)
            if description:
                upper_desc = (description.x + (brand or qty).x) / 2
                desc, _ = text_at(b, body, upper, upper_desc)
            if brand:
                lower_brand = (brand.x + (description or part).x) / 2
                brand_text, brand_score = text_at(b, body, lower_brand, qty_left)
                scores.append(brand_score)
        else:
            # Combined description; keep the actual identifier token, never guess a digit.
            lower = serial.x + 15 if serial else 0
            candidates = nearby(b, body, lower, qty_left)
            # A bilingual line may have its translated part number directly underneath.
            # Prefer a complete Latin description containing the identifier over joining it
            # to the previous translated row.
            complete = [cell for cell in candidates if re.search(r"[A-Za-z]{2,}", cell.text)
                        and re.search(r"\d", cell.text)]
            if len(complete) == 1:
                desc, score = complete[0].text, complete[0].score
            else:
                desc, score = text_at(b, body, lower, qty_left)
            scores.append(score)
            tokens = re.findall(r"[A-Za-z0-9][A-Za-z0-9._/-]*", desc)
            identifiers = [t for t in tokens if any(c.isdigit() for c in t)]
            if identifiers:
                part_text = identifiers[-1]
            # Ignore the repeated Arabic translation when there is no Latin description.
            if not re.search(r"[A-Za-z]{2,}", desc):
                continue
        if not part_text or not any(c.isalnum() for c in part_text):
            continue
        rows.append({
            "partNumber": part_text, "brand": brand_text, "description": desc,
            "quantity": str(quantity), "rate": str(price), "amount": str(total),
            "confidence": round(min(scores), 3)
        })

    def labeled_value(names, candidates, pattern=None):
        labels = [b for b in candidates if key(b.text) in names]
        for label in labels:
            right = sorted([b for b in candidates if b.x > label.x and
                            row_distance(label,b) <= max(12, min(b.h,label.h)*0.7) and
                            b.score >= 0.9], key=lambda b: (row_distance(label,b), b.x))
            for b in right:
                if pattern is None:
                    val = number(b.text)
                    if val is not None:
                        return str(val)
                else:
                    match = pattern.search(b.text.translate(DIGITS))
                    if match:
                        return match.group(0)
        return None

    invoice = labeled_value({"invoiceno", "invoicenumber", "billno"}, top, re.compile(r"^[A-Za-z0-9][A-Za-z0-9/-]{0,99}$"))
    date_text = labeled_value({"invoicedate", "date", "billdate"}, top, DATE)
    date = None
    if date_text:
        try:
            date = datetime.strptime(date_text.replace("/", "-"), "%d-%m-%Y").date().isoformat()
        except ValueError:
            pass
    payment = next(("Credit" if key(b.text) == "creditinvoice" else "Cash"
                    for b in top if key(b.text) in {"creditinvoice", "cashinvoice"}), None)
    footer_boxes = [b for b in boxes if b.y >= end_y - qty.h]
    printed_total = (labeled_value({"netamount", "grandtotal", "amountpayable"}, footer_boxes) or
                     labeled_value({"totalamount", "total"}, footer_boxes))
    printed_qty = None
    for label in footer_boxes:
        if key(label.text) in {"totalqty", "totalquantity", "total"}:
            for b in sorted(nearby(label, footer_boxes, label.x, amount.x), key=lambda b: b.x):
                val = number(b.text, True)
                if val is not None:
                    printed_qty = str(val)
                    break
            if printed_qty is not None:
                break
    # All supplier identification candidates must come from the heading, not buyer or item rows.
    title_boxes = [b for b in top if b.y < head_y * 0.54 and b.score >= 0.8]
    supplier_text = next((b.text for b in title_boxes if len(b.text) >= 12 and re.search(r"[A-Za-z]{3}", b.text)), "")
    warnings = []
    if len(rows)>100:
        raise ValueError("Maximum 100 products per invoice.")
    if not rows:
        warnings.append("No complete item rows recognized.")
    if not invoice or not date:
        warnings.append("Check invoice number and date against the original.")
    if not payment:
        warnings.append("Payment type was not printed clearly. Select Cash or Credit.")
    if printed_total is None or sum(Decimal(r["amount"]) for r in rows) != Decimal(printed_total):
        warnings.append("Printed total and recognized items differ. Check missing rows, discounts or tax.")
    if printed_qty is not None and sum(Decimal(r["quantity"]) for r in rows) != Decimal(printed_qty):
        warnings.append("Printed quantity and recognized quantity differ.")
    return {"supplierText": supplier_text, "headerTexts": [b.text for b in title_boxes],
            "invoiceNumber": invoice, "invoiceDate": date, "paymentTerms": payment,
            "printedTotal": printed_total, "printedQuantity": printed_qty, "rows": rows[:100],
            "warnings": warnings}


def extract(path, page):
    import rapidocr
    import onnxruntime
    import numpy as np
    from PIL import Image, ImageOps
    from rapidocr import RapidOCR
    onnxruntime.disable_telemetry_events()
    # The wheel includes the exact default models. Do not download at runtime.
    models = Path(rapidocr.__file__).parent / "models"
    for name in ("PP-OCRv6_det_small.onnx", "PP-OCRv6_rec_small.onnx"):
        if not (models / name).is_file():
            raise ValueError("Install the pinned local OCR models before scanning.")
    Image.MAX_IMAGE_PIXELS = 25_000_000
    if path.suffix.lower() == ".pdf":
        import pypdfium2 as pdfium
        with pdfium.PdfDocument(str(path)) as doc:
            if page < 1 or page > len(doc):
                raise ValueError("Page does not exist in this PDF.")
            pdf_page = doc[page-1]
            try:
                width, height = pdf_page.get_size()
                if min(width, height) <= 0:
                    raise ValueError("Invalid PDF page size.")
                bitmap = pdf_page.render(scale=min(2.5, 2500/max(width,height)))
                try:
                    image = bitmap.to_pil().convert("RGB").copy()
                finally:
                    bitmap.close()
            finally:
                pdf_page.close()
    else:
        if page != 1:
            raise ValueError("Images have only one page.")
        with Image.open(path) as original:
            if original.width * original.height > 25_000_000:
                raise ValueError("Image resolution is too large.")
            image = ImageOps.exif_transpose(original).convert("RGB")
    image.thumbnail((2500, 2500))
    # RapidOCR expects BGR arrays. Upright invoice text avoids digit rotation errors.
    data = np.asarray(image)[:, :, ::-1].copy()
    engine = RapidOCR(params={"Global.max_side_len":2500,
        "EngineConfig.onnxruntime.intra_op_num_threads":2,
        "EngineConfig.onnxruntime.inter_op_num_threads":1})
    result = engine(data, use_cls=False)
    boxes = []
    if result.txts is not None:
        for txt, score, coords in zip(result.txts, result.scores, result.boxes):
            xs, ys = coords[:,0], coords[:,1]
            width = float(coords[1,0]-coords[0,0])
            slope = float(coords[1,1]-coords[0,1])/width if width > 10 else 0
            boxes.append(Box(str(txt), float(score), float(xs.mean()), float(ys.mean()),
                             float(ys.max()-ys.min()), slope))
    return parse(boxes)


if __name__ == "__main__":
    try:
        print(json.dumps(extract(Path(sys.argv[1]), int(sys.argv[2])), ensure_ascii=False))
    except Exception as e:
        print("Invoice OCR failed: " + str(e), file=sys.stderr)
        sys.exit(1)
