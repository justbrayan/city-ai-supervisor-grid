const fs=require('fs');const html=fs.readFileSync(''+(process.argv[2]||__dirname+'/../prototype/v5.1/index.html')+'','utf8');
let src=html.split('<script>')[1].split('</script>')[0];
const els={};function el(){return {style:{},classList:{add(){},remove(){},toggle(){}},children:[],dataset:{},textContent:'',innerHTML:'',value:'',addEventListener(){},focus(){},click(){},querySelector(){return el()},getContext(){return new Proxy({},{get:(t,k)=>k==='measureText'?()=>({width:10}):(()=>{}),set:()=>true})},getBoundingClientRect(){return{left:0,top:0,width:1280,height:720}}};}
global.document={getElementById:id=>els[id]||(els[id]=el()),querySelectorAll:()=>[],querySelector:()=>null};
global.window={devicePixelRatio:1,addEventListener(){}};global.performance={now:()=>0};global.requestAnimationFrame=()=>{};global.navigator={};
src+=`;global.T={startLevel,loadLevel,startIncident,update,draw,get I(){return I},act,openQR,closeQR,results,get lvl(){return lvl},get lvDone(){return lvDone},get errand(){return errand},set modal(v){modal=v},get sayQ(){return sayQ},get player(){return player},stopPos,get simT(){return simT},cmin,fmt,get robots(){return robots},get peds(){return peds},get npcs(){return npcs},setWalk(p){walkTo={x:p.x,y:p.y}},set unlocked(v){unlocked=v},set mode(v){mode=v},get ALL(){return ALL},pickScenario,setTime,get sbScn(){return sbScn},rushInfo};`;
eval(src);T.unlocked=6;
function overlaps(){let c=0;const A=T.ALL;for(let i=0;i<A.length;i++)for(let j=i+1;j<A.length;j++){const a=A[i],b=A[j];if(a.pair===b||a.ghost||b.ghost)continue;if(Math.hypot(a.x-b.x,a.y-b.y)<a.r+b.r-6)c++;}return c;}
function play(n,acts,maxK){T.startLevel(n,true);let k=0,done=false,ov=0,maxOv=0;
 while(!T.lvDone&&k<(maxK||20000)){T.sayQ.length=0;T.modal=null;T.update(0.05);if(k%60==0){T.draw();const o=overlaps();ov+=o;maxOv=Math.max(maxOv,o);}k++;
  if(acts&&!done&&T.I&&T.I.key==='disc'&&T.I.f.discT0&&T.simT-T.I.f.discT0>4){done=true;T.openQR(T.I.a.B);for(const a of acts)T.act(a);T.closeQR();}
  if(k%300==0){const st=T.lvl.stops[T.errand.i];if(st){const p=T.stopPos(st);T.player.x=p.x-30;T.player.y=p.y;T.setWalk(p);}}}
 if(T.lvDone)document.getElementById('dSkip').onclick&&document.getElementById('dSkip').onclick();
 const r=T.results['L'+n];console.log('L'+n,'done',T.lvDone,'steps',k,T.fmt(T.cmin()),'|',r&&r.main&&r.main.outcome,'| ramp',r&&r.main&&r.main.ramp,'|',r&&r.main&&r.main.recourse,'| inc',r&&r.n_inc,'| overlap samples',ov,'max',maxOv,'| peds',T.peds.length,'incident still',T.I&&T.I.key,T.I&&T.I.i);}
for(const n of [1,2,3,4,5,6])play(n,n===3?["yield","escalate"]:null);
T.mode='sandbox';T.loadLevel(3);
// rapid switching: should never stack
for(const k of ['base','proto','cluster','disc']){T.pickScenario(k);for(let i=0;i<60;i++){T.sayQ.length=0;T.modal=null;T.update(0.05);}console.log('switch->',k,'active',T.I&&T.I.key,'robots',T.robots.filter(r=>!r.amb).length);}
// time change mid-run keeps scenario
T.setTime(1110);const before=T.I&&T.I.key;let pedsMax=0;for(let i=0;i<400;i++){T.sayQ.length=0;T.modal=null;T.update(0.05);pedsMax=Math.max(pedsMax,T.peds.length);}
console.log('after setTime 18:30 scenario still',before,'->',T.I&&T.I.key,'clock',T.fmt(T.cmin()),T.rushInfo(T.cmin()).label,'peds',pedsMax);
T.setTime(600);for(let i=0;i<600;i++){T.sayQ.length=0;T.modal=null;T.update(0.05);}console.log('after 10:00 clock',T.fmt(T.cmin()),'peds now',T.peds.length);
T.setTime(T.cmin()-60);console.log('-1hr ->',T.fmt(T.cmin()));T.setTime(30);console.log('wrap ->',T.fmt(T.cmin()));
// finish disc in sandbox and replay
T.pickScenario('disc');let n=0,a=false;while(T.I&&n<6000){T.sayQ.length=0;T.modal=null;T.update(0.05);n++;if(T.I&&T.I.f.discT0&&!a){a=true;T.openQR(T.I.a.B);T.act('escalate');T.closeQR();}}console.log('sandbox disc done',!T.I,'sbScn still',T.sbScn);
