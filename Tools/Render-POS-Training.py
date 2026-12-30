import os,json,subprocess
from pathlib import Path
root=Path(os.environ['DEMO_OUTPUT'])
scenes=json.loads((root/'scenes.json').read_text())
assert scenes
font='/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf'
final=root/'final'; episodes=final/'episodes'; episodes.mkdir(exist_ok=True)
def run(cmd): subprocess.run(cmd,check=True)
def clean(s): return s.replace("'",'').replace(':',' -').replace(',',' ')
parts=[]
for item in scenes:
    n=item['n']; src=root/'raw'/item['file']
    dst=episodes/f'{n:02d}_POS_Training.mp4'
    tracks=item['timeline']; assert tracks
    args=['ffmpeg','-v','error','-y','-i',str(src)]
    for t in tracks: args+=['-i',str(root/t['name'])]
    filters=[]
    for i,t in enumerate(tracks,1):
        filters.append(f'[{i}:a]aresample=48000,adelay={max(0,int(t["startMs"]))}:all=1[a{i}]')
    filters.append(''.join(f'[a{i}]' for i in range(1,len(tracks)+1))+f'amix=inputs={len(tracks)}:duration=longest:normalize=0,alimiter=limit=0.95,apad[aout]')
    label=clean(item['title'])
    vf=f"pad=1440:954:0:0:color=0x081b30,drawtext=fontfile={font}:text='NEW BATTERY HOUSE  |  LESSON {n:02d}  |  {label}':fontcolor=white:fontsize=24:x=24:y=916"
    args+=['-filter_complex',';'.join(filters),'-map','0:v:0','-map','[aout]','-vf',vf,'-r','24','-c:v','libx264','-preset','veryfast','-crf','22','-pix_fmt','yuv420p','-c:a','aac','-b:a','96k','-ac','1','-ar','48000','-shortest','-movflags','+faststart',str(dst)]
    run(args)
    info=json.loads(subprocess.check_output(['ffprobe','-v','error','-show_entries','format=duration:stream=codec_type,codec_name,width,height','-of','json',str(dst)]))
    assert {x['codec_type'] for x in info['streams']}=={'video','audio'},info
    assert float(info['format']['duration'])>=5,info
    run(['ffmpeg','-v','error','-i',str(dst),'-f','null','-'])
    print('VERIFIED VIDEO',n,info,flush=True)
    parts.append(dst)
concat=root/'concat-training.txt'
concat.write_text(''.join("file '"+str(p)+"'\n" for p in parts))
combined=final/'POS_Complete_Training_Hindi.mp4'
run(['ffmpeg','-v','error','-y','-f','concat','-safe','0','-i',str(concat),'-c','copy','-movflags','+faststart',str(combined)])
run(['ffprobe','-v','error','-show_entries','format=duration,size:stream=codec_name,width,height','-of','json',str(combined)])
run(['ffmpeg','-v','error','-i',str(combined),'-f','null','-'])
with (final/'Training_Chapter_List.txt').open('w',encoding='utf-8') as f:
    for s in scenes:
        f.write(f'{s["n"]:02d}. {s["title"]}\n')
        for t in s['timeline']: f.write('    '+t['text']+'\n')
        f.write('\n')
