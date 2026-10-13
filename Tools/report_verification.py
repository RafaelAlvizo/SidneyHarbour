from pathlib import Path
from datetime import datetime,timezone
import json,zipfile,hashlib
root=Path(__file__).resolve().parents[1];reports=root/'Reports'
def read(name):return json.loads((reports/name).read_text(encoding='utf-8-sig'))
build=read('build-result.json');logic=read('logic-tests.json');play=read('ReleaseCheck/playtest-results.json');controls=read('InputCheck/input-status.json');package=read('package.json');city=read('CityCheck/city-results.json')
assert build['result']=='Succeeded' and build['errors']==0
assert not city['errors']
cozy=read('CozyCheck/cozy-results.json')
assert cozy['version']=='0.3.0' and not cozy['errors']
assert not play['errors'] and controls['stage']=='done' and not controls['error']
with zipfile.ZipFile(package['archive']) as archive:
 assert archive.testzip() is None,'Package CRC failure'
 assert 'SidneyHarbor.exe' in archive.namelist() and 'READ ME.txt' in archive.namelist()
assembly=root/'Builds/Windows/SidneyHarbor_Data/Managed/Assembly-CSharp.dll'
with assembly.open('rb') as f:assembly_hash=hashlib.file_digest(f,'sha256').hexdigest()
for report_name in ['CozyCheck/cozy-results.json','CityCheck/city-results.json','ReleaseCheck/playtest-results.json','InputCheck/input-status.json']:
 assert (reports/report_name).stat().st_mtime>=(reports/'build-result.json').stat().st_mtime,'Stale verification report: '+report_name
summary={'verifiedUtc':datetime.now(timezone.utc).isoformat(),'version':'0.3.0','cityChecks':len(city['checks']),'cityBenchmarks':city['benchmarks'],'logicChecks':logic['passed'],'renderedGameplayChecks':play['passed'],'realKeyboardMouseChecks':len(controls['passed']),'totalPassed':logic['passed']+play['passed']+len(controls['passed'])+len(city['checks']),'buildErrors':build['errors'],'buildWarnings':build['warnings'],'runtimeFailures':play['errors'],'benchmark':{'scene':'Stationary view from the old pier toward Willow Lane; Quality preset, uncapped, 15-second sample after warmup','resolution':play['resolution'],'gpu':play['gpu'],'averageFPS':play['averageFPS'],'p95Milliseconds':play['p95Milliseconds']},'inputTestResolution':'1280x720','assemblySha256':assembly_hash,'package':package,'packageCRC':'Passed'}
summary.update(version='0.3.0',cozyChecks=len(cozy['checks']),cozyBenchmarks=cozy['benchmarks'],shops=cozy['shops'],residents=cozy['residents'])
summary['totalPassed']+=len(cozy['checks'])
summary['runtimeFailures']=cozy['errors']+city['errors']+play['errors']
(reports/'verification-summary.json').write_text(json.dumps(summary,indent=2),encoding='utf-8')
print(json.dumps(summary,indent=2))
