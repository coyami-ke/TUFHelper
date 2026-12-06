const fs=require('fs'),p=require('path'),cp=require('child_process');const root=p.resolve(__dirname,'..');
const job=process.argv[2]||'build';const file=job==='native-slider-test'?'NativeSlider.Tests/NativeSlider.Tests.csproj':job==='test'?'Multiplayer.Tests/Integration.csproj':job==='presentation-test'?'Presentation.Tests/Presentation.Tests.csproj':'Reintegrated.Build.csproj';
const args=job==='build'?['build',root+'/tools/'+file,'-c','Release','--configfile',root+'/tools/NuGet.Config','-v:minimal']:['run','--project',root+'/tools/'+file];
const r=cp.spawnSync('dotnet',args,{cwd:root,encoding:'utf8',maxBuffer:6000000});const log=(r.stdout||'')+(r.stderr||'');
fs.mkdirSync(root+'/artifacts/Reintegrated',{recursive:true});fs.writeFileSync(root+'/artifacts/Reintegrated/'+job+'.log',log);
console.log(log.split('\n').filter(l=>job==='build'?/error|오류|경고 \d|경과|->/.test(l):true).slice(-70).join('\n'));if(r.error)console.log(r.error.message);process.exitCode=r.status??1;
