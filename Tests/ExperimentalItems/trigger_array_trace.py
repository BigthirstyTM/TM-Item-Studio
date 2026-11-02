"""Sample native position and player checkpoint count through one motion cycle."""
import json,time
from pathlib import Path
import native_lab as lab
lab.ROOT=Path('artifacts/trigger-array-lab')
assert lab.call('GetMode')['mode']=='MapEditor'
assert lab.call('GetMapInfo')['name'].startswith('TMIS Experiment')
lab.call('OpenMapInEditor',{'path':'TMIS_ExpE_SharedGhost.Map.Gbx','waitMs':1500})
for _ in range(30):
    if lab.call('GetReadiness',{'want':'editor'}).get('ready'):break
    time.sleep(.5)
else:raise RuntimeError('Editor not ready')
assert lab.call('GetItems')['total']==1
lab.call('ControlValidation',{'action':'testFromCoord','x':10,'y':9,'z':10,'dir':'North'})
time.sleep(1)
rows=[];started=time.monotonic()
try:
    while time.monotonic()-started<12:
        vehicle=lab.call('GetVehicleState').get('state',{})
        race=lab.call('GetRaceData').get('players',[])
        rows.append({'seconds':time.monotonic()-started,'position':vehicle.get('position'),'velocity':vehicle.get('worldVel'),'players':race})
        time.sleep(.1)
finally:
    (lab.ROOT/'SharedGhost-trace.json').write_text(json.dumps(rows,indent=2),encoding='utf-8')
    lab.call('ControlValidation',{'action':'requestLeavePlayground'})
print(json.dumps([r for i,r in enumerate(rows)if i==0 or r['players'] and (not rows[i-1]['players']or r['players'][0]['cpCount']!=rows[i-1]['players'][0]['cpCount'])]))
