"""Assemble real native footage, with explicit limits, into a reviewable package."""
import json,subprocess,zipfile
from pathlib import Path
from PIL import Image,ImageDraw,ImageFont

root=Path('artifacts/itemtype-lab')
labels=['Undefined','Ornament','PickUp','Character','Vehicle','Spot','Cannon','Group','Decal','Turret','Wagon','EntitySpawner']
font=ImageFont.truetype('C:/Windows/Fonts/arial.ttf',26)
small=ImageFont.truetype('C:/Windows/Fonts/arial.ttf',20)
clips=[];rows=[]
for label in labels:
    result=json.loads((root/(label+'-native.json')).read_text(encoding='utf-8'))
    if not result.get('testEntered'):raise RuntimeError('No native run: '+label)
    title=Image.new('RGBA',(1280,88),(0,0,0,230));draw=ImageDraw.Draw(title)
    draw.text((20,8),'ItemType '+label+' | Actual Trackmania 2020 capture',font=font,fill='white')
    draw.text((20,46),'Model visibility test. Special gameplay behavior is NOT demonstrated.',font=small,fill='#ffd584')
    caption=root/(label+'-caption.png');title.save(caption)
    clip=root/(label+'-captioned.mp4')
    subprocess.run(['ffmpeg','-v','error','-y','-ss','1','-i',str(root/(label+'.mp4')),'-i',str(caption),'-filter_complex','overlay=0:0','-t','3.5','-an','-c:v','libx264','-preset','veryfast','-crf','20','-pix_fmt','yuv420p',str(clip)],check=True)
    clips.append("file '"+clip.name+"'")
    rows.append({'type':label,'modelVisible':True,'specializedGameplay':'unproven','nativeEvidence':label+'-native.json'})
(root/'concat.txt').write_text('\n'.join(clips),encoding='utf-8')
subprocess.run(['ffmpeg','-v','error','-y','-f','concat','-safe','0','-i',str(root/'concat.txt'),'-c','copy',str(root/'ItemType-native-showcase.mp4')],check=True)
rows.append({'type':'Block','fabricatedProbe':'crashed; quarantined','nativeGraphCopy':'round-tripped and native FID-loaded; custom block placement unresolved'})
for label in ['Vehicle_Native','Character_Native']:
    rows.append({'type':label,'nativeGraph':'not retained as an anchored item (GetItems total 0)'})
(root/'results-summary.json').write_text(json.dumps(rows,indent=2),encoding='utf-8')
readme='''Native ItemType research pack — NOT a pack of functioning gameplay controllers.
The 12 procedural files have distinct recognizable meshes and were visible in native editor test runs.
Changing ItemType alone does not implement collection, shooting, spawning, or vehicle control.
The BlockNative copy preserves BabyFinRing's graph; native load passed, placement is not proven.
Unsafe crash fixtures are excluded. Raw telemetry and footage remain in artifacts/itemtype-lab.
'''
(root/'README.txt').write_text(readme,encoding='utf-8')
with zipfile.ZipFile(root/'TMIS-ItemType-research.zip','w',zipfile.ZIP_DEFLATED)as out:
    for label in labels:
        p=root/('TMIS_Lab_'+label+'.Item.Gbx');out.write(p,'Items/TMIS_ItemTypeLab/'+p.name)
    p=root/'TMIS_Lab_BlockNative.Block.Gbx'
    if p.exists():out.write(p,'Blocks/TMIS_ItemTypeLab/'+p.name)
    for name in ['README.txt','results-summary.json','type-manifest.json']:
        out.write(root/name,name)
print(root/'ItemType-native-showcase.mp4')

# Two real runs side by side. Counts are read from player telemetry, not the
# map-wide cpCount (which is the number of checkpoints in the map).
counts=[]
for label in ['CheckpointMovingOutside','CheckpointMovingInside']:
    evidence=json.loads((root/(label+'-native.json')).read_text(encoding='utf-8'))
    counts.append(evidence['raceAfter']['players'][0]['cpCount'])
caption=Image.new('RGBA',(1280,95),(0,0,0,235));draw=ImageDraw.Draw(caption)
draw.text((16,8),'Moving ring crosses car | player CP = '+str(counts[0]),font=small,fill='white')
draw.text((650,8),'Car at original trigger | player CP = '+str(counts[1]),font=small,fill='white')
draw.text((16,45),'Native result: the checkpoint trigger remains at its original location.',font=font,fill='#ffd584')
caption.save(root/'checkpoint-caption.png')
subprocess.run(['ffmpeg','-v','error','-y','-i',str(root/'CheckpointMovingOutside.mp4'),'-i',str(root/'CheckpointMovingInside.mp4'),'-i',str(root/'checkpoint-caption.png'),'-filter_complex','[0:v]scale=640:360[a];[1:v]scale=640:360[b];[a][b]hstack,pad=1280:455:0:95[c];[c][2:v]overlay=0:0','-t','10','-an','-c:v','libx264','-preset','veryfast','-crf','20','-pix_fmt','yuv420p',str(root/'Checkpoint-native-comparison.mp4')],check=True)
