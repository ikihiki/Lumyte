"""Validate real maintained-lane results; never count skips as passes."""
import argparse,json,xml.etree.ElementTree as ET
from pathlib import Path
SCOPES=[('cpu','Lumyte.Graphics.Drawing2D.Tests'),('cpu','Lumyte.Graphics.Tests'),('cpu','Lumyte.UI.Application.Tests'),('integration','Lumyte.UI.Application.Tests'),('gpu','Lumyte.Graphics.Tests'),('gpu','Lumyte.UI.Application.Tests')]
REQUIRED={('cpu','Lumyte.Graphics.Drawing2D.Tests'):['UnitOpacityRegressionTests.NonunitLayersReachPhysical256InstructionBoundary','UnitOpacityRegressionTests.NegativeZeroOpacityRetainsChildAndSign','UnitOpacityTests.UnitImageMatchesBareChild','UnitOpacityRetirementTests.ImageFramesRequireCompletionAndCommandDisposalAsync'],('cpu','Lumyte.UI.Application.Tests'):['VisualResourceTests.ImageAndBudgetSurviveOwnerReleaseAndFailedGpuWaitAsync'],('integration','Lumyte.UI.Application.Tests'):['VisualResourceTests.CompletingAnOlderCompositeDoesNotOpenThePageGateAsync'],('gpu','Lumyte.Graphics.Tests'):['Drawing2DTests.VulkanProgramCapacitiesAsync','Drawing2DTests.WgpuProgramCapacitiesAsync','Drawing2DTests.VulkanPaintAndCompositeAsync','Drawing2DTests.WgpuPaintAndCompositeAsync','Drawing2DTests.VulkanUnitOpacityFloatImageAsync','Drawing2DTests.WgpuUnitOpacityFloatImageAsync']}
def normalized(name):return name.split('(',1)[0]
def read_trx(path):
 root=ET.parse(path).getroot();ns={'t':root.tag.split('}')[0].lstrip('{')};rows=[]
 for row in root.findall('.//t:UnitTestResult',ns):rows.append(dict(name=row.attrib['testName'],method=normalized(row.attrib['testName']),outcome=row.attrib['outcome'],detail=' '.join(row.itertext()).strip()))
 if not rows:raise ValueError('empty TRX')
 if any(x['outcome'] not in ('Passed','NotExecuted') for x in rows):raise ValueError('failed or unknown result')
 return rows

def validate(rows,selected,lane,project):
 if len(rows)<len(selected):raise ValueError('discovered case undercount')
 found={r['method'] for r in rows};expected={normalized(c['Name']) for c in selected}
 if not expected.issubset(found):raise ValueError('discovered methods missing from TRX')
 skipped=[r for r in rows if r['outcome']!='Passed']
 # Optional mesh-feature/native-presentation skips in the broader Graphics suite
 # are reported, not promoted to passing coverage. Every Drawing2D case must pass.
 if skipped and not (lane=='gpu' and project=='Lumyte.Graphics.Tests'):raise ValueError('unexpected skipped mandatory scope')
 if any('.Drawing2DTests.' in r['method'] for r in skipped):raise ValueError('Drawing2D GPU skipped')
 for suffix in REQUIRED.get((lane,project),[]):
  matching=[r for r in rows if r['method'].endswith(suffix)]
  if not matching or any(r['outcome']!='Passed' for r in matching):raise ValueError('mandatory case absent or skipped:'+suffix)
 return dict(passed=sum(r['outcome']=='Passed' for r in rows),skipped=skipped,total=len(rows),discoveredCases=len(selected))

def main():
 p=argparse.ArgumentParser(description=__doc__);p.add_argument('artifacts',type=Path);a=p.parse_args();results=[]
 inventories=[]
 for q in (a.artifacts/'test-lanes').glob('inventory-*/*.json'):
  value=json.loads(q.read_text())
  if value['Error'] is not None:raise ValueError('discovery inventory error')
  inventories.append(value)
 for lane,project in SCOPES:
  matching=[x for x in inventories if Path(x['Project']).name==project+'.csproj']
  if not matching:raise ValueError('missing real discovery inventory')
  selected=max(([c for c in x['Cases'] if c['Lane'].lower()==lane] for x in matching),key=len)
  if not selected:raise ValueError('empty selected discovery inventory')
  rows=read_trx(a.artifacts/'test-results'/lane/(project+'.trx'));results.append(dict(lane=lane,project=project,**validate(rows,selected,lane,project)))
 for backend in ('Vulkan','Wgpu'):
  rows=read_trx(a.artifacts/'test-results/cold'/('cold-'+backend+'.trx'))
  if len(rows)!=1 or rows[0]['outcome']!='Passed' or not rows[0]['method'].endswith('Drawing2DTests.'+backend+'ProgramCapacitiesAsync'):raise ValueError('cold physical256 not executed')
  results.append(dict(lane='cold',backend=backend,passed=1,skipped=[],total=1))
 info=(a.artifacts/'opacity-regression/vulkaninfo.txt').read_text().lower()
 if 'llvmpipe' not in info and 'lavapipe' not in info:raise ValueError('software Vulkan identity unverified')
 validation=a.artifacts/'test-results/vulkan-pipeline-benchmark.jsonl'
 if not validation.is_file() or validation.stat().st_size==0:raise ValueError('pipeline validation output missing')
 report=dict(qualified=True,softwareGpuOnly=True,scopes=results,limits=['Optional non-Drawing2D Graphics GPU skips are separately reported, not passing coverage','Not real-hardware, Direct3D12 or all repository GPU-project coverage'])
 (a.artifacts/'opacity-regression/verification.json').write_text(json.dumps(report,indent=2)+chr(10));print(json.dumps(report,indent=2))
if __name__=='__main__':main()
