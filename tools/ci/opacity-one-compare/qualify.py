"""Reject control differences beyond MVIDs and the intended compiler method."""
import argparse,json,os,subprocess
from pathlib import Path

def qualify(value):
 rows=value['rows'];result=[];changed=[]
 if len(rows)!=36:raise ValueError('assembly count')
 for r in rows:
  a=r['baseline'];b=r['candidate'];name=r['name']
  if a['resourceHash']!=b['resourceHash'] or a['resourceBytes']!=b['resourceBytes'] or a['fieldInitializers']!=b['fieldInitializers']:raise ValueError('resource/static data mismatch')
  for x in (a,b):
   if not all(x[k] for k in ('metadataCopied','methodBodiesCopied','resourcesCopied','fieldDataCopied')):raise ValueError('deployed bytes unverified')
  am={x['token']:x for x in a['methods']};bm={x['token']:x for x in b['methods']}
  if am.keys()!=bm.keys():raise ValueError('method inventory')
  methods=[am[t]['name'] for t in am if am[t]!=bm[t]]
  if a['normalizedMetadata']!=b['normalizedMetadata']:raise ValueError('CLI metadata mismatch')
  if name!='Lumyte.Graphics.Drawing2D.dll' and methods:raise ValueError('unmodified control mismatch')
  changed.extend(methods);result.append(dict(name=name,changedMethods=methods,resourceParity=True,staticDataParity=True,deployedVerified=True))
 if changed!=['Lumyte.Graphics.Drawing2D.DrawingProgram2D::CompilePaint']:raise ValueError('unexpected changed method')
 return dict(qualified=True,assemblyCount=len(rows),changedMethods=changed,rows=result)

def main():
 p=argparse.ArgumentParser();p.add_argument('baseline',type=Path);p.add_argument('candidate',type=Path);p.add_argument('baselineFramework',type=Path);p.add_argument('candidateFramework',type=Path);p.add_argument('scratch',type=Path);a=p.parse_args();a.scratch.mkdir(parents=True,exist_ok=False)
 if {q.name for q in a.baseline.glob('Lumyte*.dll')}!={q.name for q in a.candidate.glob('Lumyte*.dll')}:raise ValueError('assembly set')
 sdk=Path(os.environ['DOTNET_ROOT']).resolve();source=Path(__file__).with_name('ParityReader.cs').resolve();refs=sdk/'packs/Microsoft.NETCore.App.Ref/10.0.14/ref/net10.0';assembly=(a.scratch/'ParityReader.dll').resolve();rsp=(a.scratch/'compile.rsp').resolve()
 rsp.write_text(chr(10).join(['-target:exe','-langversion:preview','-nullable:enable','-warnaserror+','-out:'+str(assembly),*['-r:'+str(q) for q in sorted(refs.glob('*.dll'))],str(source)]))
 subprocess.run([str(sdk/'dotnet'),'exec',str(sdk/'sdk/10.0.403/Roslyn/bincore/csc.dll'),'-noconfig','@'+str(rsp)],check=True)
 (a.scratch/'ParityReader.runtimeconfig.json').write_text('{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.14"},"rollForward":"Disable"}}')
 with (a.scratch/'raw.json').open('xb') as f:subprocess.run([str(sdk/'dotnet'),str(assembly),str(a.baseline),str(a.candidate),str(a.baselineFramework),str(a.candidateFramework)],stdout=f,check=True)
 result=qualify(json.loads((a.scratch/'raw.json').read_text()));(a.scratch/'qualification.json').write_text(json.dumps(result,indent=2)+chr(10))
 print('qualified36managedassemblies; soleCompilePaintmethoddelta')
if __name__=='__main__':main()
