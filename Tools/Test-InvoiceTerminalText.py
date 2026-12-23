# Text extraction is CI-only; production report is a static RDLC.
import os,re
from pathlib import Path
from pypdf import PdfReader
root=Path(os.environ["RUNNER_TEMP"])/"fixed-invoice-test"
files=list(root.rglob("*-A4.pdf"))
assert len(files)>=14, f"Expected all invoice scenarios, got {len(files)}"
for path in files:
    expected="201" if path.name.startswith("en-KW-") else "101"
    actual=" ".join(PdfReader(path).pages[0].extract_text().split())
    assert re.search(r"POS\s+Terminal\s*:\s*"+expected+r"\b",actual,re.I), (path.name,actual[:800])
    print("PASS saved POS terminal",expected,path.name)

for path in files:
    if "-settings-" not in path.name: continue
    actual=" ".join(PdfReader(path).pages[0].extract_text().split())
    grouped="-grouped-" in path.name
    assert ("1,234.500" if grouped else "1234.500") in actual, (path.name,actual)
    assert ("KD" if grouped else "KWD")+" " in actual, (path.name,actual)
    assert ("ARABIC-PART-FIXTURE" in actual)==grouped, (path.name,actual)
    assert bool(re.search(r"VAT\s*\(5\s*%\)",actual))==grouped, (path.name,actual)
    assert ("61.725" in actual), (path.name,actual)
    print("PASS static invoice settings",path.name)
