
import json, os, subprocess
from pathlib import Path
root=Path(os.environ["DEMO_OUTPUT"])
scenes=json.loads((root/"scenes.json").read_text())
assert len(scenes)>=4
font="/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf"
def run(cmd): subprocess.run(cmd,check=True)
def clean(t): return t.replace("'", "").replace(":", " -").replace(",", " ")
for portrait in (False, True):
    parts=[]
    for i,s in enumerate(scenes,1):
        f=root/"raw"/s["file"]
        out=root/"raw"/("v" if portrait else "h")
        out.mkdir(exist_ok=True)
        p=out/f"part{i:02d}.mp4"
        label=clean(s["title"])
        if portrait:
            # Uncropped real desktop footage centered on an Instagram 9:16 composition.
            vf=f"scale=1080:-2,pad=1080:1920:0:495:color=0x081b30,drawtext=fontfile={font}:text='NEW BATTERY HOUSE':fontcolor=white:fontsize=58:x=(w-tw)/2:y=190,drawtext=fontfile={font}:text='Battery Shop ERP - Working demo':fontcolor=0x70e8cf:fontsize=32:x=(w-tw)/2:y=280,drawtext=fontfile={font}:text='{i:02d}  {label}':fontcolor=white:fontsize=31:x=(w-tw)/2:y=1250,drawtext=fontfile={font}:text='Actual software - fictional demo data':fontcolor=0x9db5c8:fontsize=23:x=(w-tw)/2:y=1320"
        else:
            vf=f"scale=1440:900,pad=1440:954:0:0:color=0x081b30,drawtext=fontfile={font}:text='NEW BATTERY HOUSE  |  {i:02d}  {label}  |  DEMO DATA':fontcolor=white:fontsize=24:x=24:y=916"
        run(["ffmpeg","-v","error","-y","-ss","0.5","-i",str(f),"-vf",vf,"-r","24","-an","-c:v","libx264","-preset","fast","-crf","23","-pix_fmt","yuv420p",str(p)])
        parts.append(p)
    concat=out/"concat.txt"
    concat.write_text("".join("file '"+str(p)+"'\n" for p in parts))
    final=root/"final"/("New_Battery_House_Instagram_Reel.mp4" if portrait else "New_Battery_House_Full_Demo.mp4")
    run(["ffmpeg","-v","error","-y","-f","concat","-safe","0","-i",str(concat),"-c","copy","-movflags","+faststart",str(final)])
    run(["ffprobe","-v","error","-show_entries","format=duration,size:stream=width,height,codec_name","-of","json",str(final)])
    run(["ffmpeg","-v","error","-i",str(final),"-f","null","-"])
(root/"final"/"recorded-scenes.json").write_text(json.dumps(scenes,indent=2))
