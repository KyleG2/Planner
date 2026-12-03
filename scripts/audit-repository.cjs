// Read-only publication preflight. Reports locations and categories, never secret values.
// This is a focused guard, not a substitute for a maintained full secret scanner/review.
const fs=require('node:fs'),path=require('node:path'),{execFileSync}=require('node:child_process');
const root=path.resolve(__dirname,'..'),history=process.argv.includes('--history'),strict=process.argv.includes('--strict');
const git=(...args)=>execFileSync('git',['-C',root,...args],{encoding:'utf8',maxBuffer:32*1024*1024,windowsHide:true});
const forbidden=/(^|\/)(bin|obj|\.vs|artifacts|tmp|output)\/|\.(?:user|suo|pubxml|bak|bacpac|mdf|ldf|pfx|p12|pem|key|age|publish\.xml)$|(^|\/)(?:\.env(?:\.(?!example$).*)?|secrets\.json)$/i;
const signatures=[
 ['private key',/-----BEGIN (?:RSA |EC |OPENSSH |ENCRYPTED )?PRIVATE KEY-----/g],
 ['GitHub token',/\b(?:gh[pousr]_[A-Za-z0-9]{30,}|github_pat_[A-Za-z0-9_]{40,})\b/g],
 ['AWS access key',/\b(?:AKIA|ASIA)[A-Z0-9]{16}\b/g],
 ['password-bearing connection string',/\b(?:Password|Pwd)\s*=\s*(?:"[^"\r\n]{4,}"|'[^'\r\n]{4,}'|[^;\s"']{4,})/gi]
];
let findings=0,blobs=0;
function inspect(name,buffer,label){
 if(buffer.includes(0))return;
 const text=buffer.toString('utf8');
 for(const [kind,pattern]of signatures){
  pattern.lastIndex=0;let match;
  while((match=pattern.exec(text))){
   if(kind==='password-bearing connection string'){
    // A password variable assignment or a quoting assertion is not a connection string.
    // Require another SQL connection field on the same source line, in either field order.
    const start=text.lastIndexOf('\n',match.index)+1,end=text.indexOf('\n',match.index);
    const sourceLine=text.slice(start,end<0?text.length:end);
    if(!/\b(?:Server|Data Source|Address|Addr|Network Address|Database|Initial Catalog|User ID|UID)\s*=/i.test(sourceLine))continue;
   }
   // Examples/code construction are reviewed separately; never print the matched value.
   if(kind==='password-bearing connection string'&&/[<>{}$]|(?:your|example|placeholder|quoted|redacted|GetEnvironmentVariable)/i.test(match[0]))continue;
   const line=text.slice(0,match.index).split('\n').length;
   console.log(`${label} ${name}:${line}: potential ${kind}`);findings++;
  }
 }
}
try{
 const tracked=git('ls-files','-z').split('\0').filter(Boolean);
 const candidates=[...new Set([...tracked,...git('ls-files','--others','--exclude-standard','-z').split('\0').filter(Boolean)])];
 for(const name of candidates){
  if(forbidden.test(name)){if(tracked.includes(name)){console.log(`TRACKED ${name}: exclude from a public source repository`);findings++;}continue;}
  const file=path.resolve(root,name);
  if(!file.startsWith(root+path.sep))throw Error('Tracked path leaves project');
  if(fs.existsSync(file)&&fs.statSync(file).isFile())inspect(name,fs.readFileSync(file),'CURRENT');
 }
 console.log(`Inspected ${candidates.length} project source candidates, including ${tracked.length} tracked paths; generated/private exclusions are skipped.`);
 if(history){
  const objects=git('rev-list','--objects','--all').trim().split('\n').filter(Boolean);
  for(const item of objects){
   const split=item.indexOf(' ');if(split<0)continue;
   const id=item.slice(0,split),name=item.slice(split+1);
   if(git('cat-file','-t',id).trim()!=='blob')continue;
   const size=Number(git('cat-file','-s',id));
   if(size>2*1024*1024){console.log(`HISTORY ${name}: large blob requires manual review`);findings++;continue;}
   const bytes=execFileSync('git',['-C',root,'cat-file','blob',id],{maxBuffer:3*1024*1024,windowsHide:true});
   inspect(name,bytes,'HISTORY');blobs++;
   if(forbidden.test(name)){console.log(`HISTORY ${name}: excluded file exists in history`);findings++;}
  }
  console.log(`Inspected ${blobs} historical blobs from locally available refs; unreachable/remote-only objects are outside this scan.`);
 }
 console.log(`${findings} review findings. Values are redacted. Human review and a full secret scan are still required before publication.`);
 if(strict&&findings)process.exitCode=1;
}catch(error){console.error('Audit could not finish: '+error.message);process.exitCode=2;}
