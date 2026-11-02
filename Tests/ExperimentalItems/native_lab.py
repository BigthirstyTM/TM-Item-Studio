"""Bounded native experiments and window video. Requires an already running local TM bridge.
Never edits a user map: only opens generated TMIS_Lab/Exp maps supplied explicitly.
"""
import argparse,datetime,importlib.util,json,subprocess,time,wave,threading,re,sys
from pathlib import Path
spec=importlib.util.spec_from_file_location('bridge',Path.home()/'OpenplanetPlugins/tm-control-mcp/tools/call.py');bridge=importlib.util.module_from_spec(spec);spec.loader.exec_module(bridge)
ROOT=Path('artifacts/itemtype-lab');ROOT.mkdir(parents=True,exist_ok=True)
def call(tool,payload=None):
    request={'route':'call','tool':tool,'input':payload or {}}
    record={'utc':datetime.datetime.now(datetime.timezone.utc).isoformat(),'request':request}
    try:
        response=bridge.send_request('127.0.0.1',30006,30,request);record['response']=response
    except Exception as e:record['error']=str(e);raise
    finally:
        with (ROOT/'native-calls.jsonl').open('a',encoding='utf-8')as f:f.write(json.dumps(record)+'\n')
    result=(response.get('data')or{}).get('result',{});output=result.get('output',{})
    if not response.get('ok')or not result.get('success')or output.get('ok')is False:raise RuntimeError(str(response))
    return output

def record_loopback(path,seconds):
    """Capture output audio only; never select a microphone as fallback."""
    import pyaudiowpatch as audio
    with audio.PyAudio() as host:
        device=host.get_default_wasapi_loopback()
        if not device.get('isLoopbackDevice'):raise RuntimeError('Output loopback required')
        rate=int(device['defaultSampleRate']);channels=int(device['maxInputChannels'])
        with wave.open(str(path),'wb')as out:
            out.setnchannels(channels);out.setsampwidth(2);out.setframerate(rate)
            with host.open(format=audio.paInt16,channels=channels,rate=rate,input=True,input_device_index=device['index'],frames_per_buffer=1024)as stream:
                for _ in range(int(rate*seconds/1024)):out.writeframes(stream.read(1024,exception_on_overflow=False))

def probe(label,mapfile,seconds=7,loopback=False):
    if not re.fullmatch(r'[A-Za-z0-9_-]+',label):raise ValueError('Use a plain evidence label')
    if not 3<=seconds<=60:raise ValueError('Capture must be 3..60 seconds')
    if (ROOT/(label+'.mp4')).exists():raise FileExistsError('Use a new label to preserve previous evidence')
    if not Path(mapfile).name.startswith(('TMIS_Lab_','TMIS_Exp')):raise ValueError('Expected a generated disposable lab map')
    result={'label':label,'map':mapfile,'started':datetime.datetime.now(datetime.timezone.utc).isoformat()}
    try:
        mode=call('GetMode')['mode']
        if mode=='MapEditor_Test':call('ControlValidation',{'action':'requestLeavePlayground'})
        elif mode not in ['Menu','MapEditor']:raise RuntimeError('Unexpected game mode '+mode)
        if mode=='MapEditor' and not call('GetMapInfo').get('name','').startswith(('TMIS Experiment','TMIS Lab')):raise RuntimeError('Refusing to replace a non-lab map')
        call('OpenMapInEditor',{'path':mapfile,'waitMs':1500})
        ready=False
        for _ in range(30):
            state=call('GetReadiness',{'want':'editor'})
            if state.get('ready'):ready=True;break
            if state.get('dialog',{}).get('hasFrame') and state['dialog'].get('dialogKind')!='wait':raise RuntimeError('Map blocked by dialog: '+str(state['dialog']))
            time.sleep(.5)
        if not ready:raise RuntimeError('Editor readiness deadline expired')
        result['items']=call('GetItems');result['mapInfo']=call('GetMapInfo')
        if result['items']['total']!=1:raise RuntimeError('Expected exactly one candidate')
        result['placed']=True
        audio_thread=None
        if loopback:
            audio_path=ROOT/(label+'-output.wav')
            audio_errors=[]
            def capture_audio():
                try:record_loopback(audio_path,seconds+8)
                except Exception as error:audio_errors.append(str(error))
            audio_thread=threading.Thread(target=capture_audio,daemon=True);audio_thread.start()
        call('ControlValidation',{'action':'testFromCoord','x':10,'y':9,'z':10,'dir':'North'})
        time.sleep(1)
        result['camera']=call('ControlPlayCamera',{'action':'set_position','x':350,'y':18,'z':319,'target':{'x':336,'y':11,'z':336},'fov':60})
        video=ROOT/(label+'.mp4');log=ROOT/(label+'-record.log')
        result['before']=call('GetVehicleState');result['raceBefore']=call('GetRaceData')
        with log.open('w')as f:
            recording=subprocess.run(['ffmpeg','-hide_banner','-n','-f','gdigrab','-framerate','30','-draw_mouse','0','-i','title=Trackmania','-t',str(seconds),'-vf','scale=1280:720','-c:v','libx264','-preset','veryfast','-crf','20','-pix_fmt','yuv420p',str(video)],stdout=f,stderr=f,timeout=seconds+30)
        if recording.returncode:raise RuntimeError('Video capture failed: '+str(log))
        result['video']=str(video);result['after']=call('GetVehicleState');result['raceAfter']=call('GetRaceData');result['testEntered']=True
        subprocess.run(['ffmpeg','-v','error','-n','-ss','3','-i',str(video),'-frames:v','1',str(ROOT/(label+'.png'))],check=True)
        if audio_thread:
            audio_thread.join(timeout=20)
            if audio_thread.is_alive():raise RuntimeError('Loopback capture did not finish')
            if audio_errors:raise RuntimeError('Loopback capture failed: '+str(audio_errors))
            with wave.open(str(audio_path),'rb')as audio_file:
                if audio_file.getnframes()==0:raise RuntimeError('Empty loopback capture')
            result['outputAudio']=str(audio_path)
        call('ControlValidation',{'action':'requestLeavePlayground'})
    except Exception as e:result['error']=str(e)
    (ROOT/(label+'-native.json')).write_text(json.dumps(result,indent=2),encoding='utf-8')
    print(json.dumps({k:v for k,v in result.items()if k in ['label','placed','testEntered','error','video']}),flush=True)
    return result
if __name__=='__main__':
    p=argparse.ArgumentParser();p.add_argument('label');p.add_argument('map');p.add_argument('--seconds',type=int,default=7);p.add_argument('--loopback',action='store_true');a=p.parse_args();result=probe(a.label,a.map,a.seconds,a.loopback);sys.exit(1 if 'error' in result else 0)
