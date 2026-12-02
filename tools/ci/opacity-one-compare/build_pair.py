"""Normal paired browser source publishes; no dependency on expired historical artifacts."""
import argparse,hashlib,json,os,shutil,subprocess
from pathlib import Path
BASE='d841ca5684147d7f1c88584304410da8e26dce23';FILE='src/Graphics/Lumyte.Graphics.Drawing2D/Rendering/DrawingProgram2D.cs';BASEHASH='caff8aa9670469b5debe1295ed437854859bb47b42ab79de124d3c0d2f1bfb2c';CANDHASH='4c923f9f1702b9ba6714e72a279e0048fc412fb4441a52657d60f8fc9d0f256d'
def digest(p):return hashlib.sha256(p.read_bytes()).hexdigest()
def run(args,cwd,log):
 with log.open('xb') as f:subprocess.run(args,cwd=cwd,stdout=f,stderr=subprocess.STDOUT,check=True,timeout=1200)
def main():
 p=argparse.ArgumentParser(description=__doc__);p.add_argument('baseline',type=Path);p.add_argument('output',type=Path);a=p.parse_args();root=Path.cwd().resolve();base=a.baseline.resolve();out=a.output.resolve();out.mkdir(parents=True,exist_ok=False);build=out/'build';build.mkdir()
 if digest(root/FILE)!=CANDHASH:raise ValueError('candidate identity')
 original=subprocess.check_output(['git','show',BASE+':'+FILE],cwd=root)
 if hashlib.sha256(original).hexdigest()!=BASEHASH:raise ValueError('baseline identity')
 subprocess.run(['git','worktree','add','--detach',str(base),'HEAD'],check=True);(base/FILE).write_bytes(original)
 for source in (base,root):
  changed=subprocess.check_output(['git','diff',BASE,'--name-only','--','src'],cwd=source,text=True).splitlines()
  if changed!= ([] if source==base else [FILE]):raise ValueError('unexpected product source delta')
 sdk=Path(os.environ['DOTNET_ROOT']).resolve();dotnet=str(sdk/'dotnet');slang=shutil.which('slangc')
 if not slang or subprocess.check_output([dotnet,'--version'],text=True).strip()!='10.0.403':raise ValueError('toolchain')
 (build/'toolchain.json').write_text(json.dumps(dict(sdk='10.0.403',dotnetSha256=digest(Path(dotnet)),slangSha256=digest(Path(slang).resolve()),comparisonOnlyShaderTargets=['wgsl']),indent=2)+chr(10))
 target=root/'tools/ci/opacity-one-compare/WgslOnly.targets';project='samples/Lumyte.UI.Transitions.Browser.Sample/Lumyte.UI.Transitions.Browser.Sample.csproj';linked={}
 for label,source in (('baseline',base),('candidate',root)):
  output=out/label
  run([dotnet,'restore',project,'-v:minimal'],source,build/(label+'-restore.log'))
  run([dotnet,'publish',project,'-c','Release','--no-restore','-m:1','-o',str(output),'-p:PathMap='+str(source)+'=/_/','-p:CustomBeforeMicrosoftCommonTargets='+str(target),'-p:SlangCompilerPath='+slang,'-p:DotNetHostPath='+dotnet,'-v:normal'],source,build/(label+'-publish.log'))
  dirs=[q for q in (source/'samples/Lumyte.UI.Transitions.Browser.Sample/obj/Release').rglob('linked') if (q/'Lumyte.Graphics.Drawing2D.dll').is_file()]
  if len(dirs)!=1:raise ValueError('linked directory identity')
  linked[label]=build/(label+'-linked');shutil.copytree(dirs[0],linked[label])
  files={str(q.relative_to(output)):dict(bytes=q.stat().st_size,sha256=digest(q)) for q in sorted(output.rglob('*')) if q.is_file()}
  (build/(label+'-manifest.json')).write_text(json.dumps(dict(head=subprocess.check_output(['git','rev-parse','HEAD'],cwd=source,text=True).strip(),compilerSourceSha=digest(source/FILE),files=files),indent=2)+chr(10))
 subprocess.run(['python3',str(root/'tools/ci/opacity-one-compare/check_wgsl.py'),str(base),str(root),str(build/'shader-parity.json')],check=True)
 subprocess.run(['python3',str(root/'tools/ci/opacity-one-compare/qualify.py'),str(linked['baseline']),str(linked['candidate']),str(out/'baseline/wwwroot/_framework'),str(out/'candidate/wwwroot/_framework'),str(out/'parity')],check=True)
 print('both publications qualified before measurement')
if __name__=='__main__':main()
