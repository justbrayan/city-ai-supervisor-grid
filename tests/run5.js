const fs=require('fs');const html=fs.readFileSync('/home/claude/sidewalk/v5.html','utf8');
let src=html.split('<script>')[1].split('</script>')[0];
const els={};function el(){return {style:{},classList:{add(){},remove(){},toggle(){}},children:[],dataset:{},textContent:'',innerHTML:'',value:'',addEventListener(){},focus(){},click(){},querySelector(){return el()},getContext(){return new Proxy({},{get:(t,k)=>k==='measureText'?()=>({width:10}):(()=>{}),set:()=>true})},getBoundingClientRect(){return{left:0,top:0,width:1280,height:720}}};}
global.document={getElementById:id=>els[id]||(els[id]=el()),querySelectorAll:()=>[],querySelector:()=>null};
global.window={devicePixelRatio:1,addEventListener(){}};global.performance={now:()=>0};global.requestAnimationFrame=()=>{};global.navigator={};
src+=`;global.T={startLevel,loadLevel,startIncident,update,draw,get I(){return I},act,openQR,closeQR,results,get lvl(){return lvl},get lvDone(){return lvDone},get errand(){return errand},set modal(v){modal=v},get sayQ(){return sayQ},get player(){return player},stopPos,get simT(){return simT},cmin,fmt,get robots(){return robots},get peds(){return peds},get npcs(){return npcs},setWalk(p){walkTo={x:p.x,y:p.y}},set unlocked(v){unlocked=v},set mode(v){mode=v},get ALL(){return ALL}};`;
eval(src);T.unlocked=6;
function overlaps(){let c=0;const A=T.ALL;for(let i=0;i<A.length;i++)for(let j=i+1;j<A.length;j++){const a=A[i],b=A[j];if(a.pair===b||a.ghost||b.ghost)continue;if(Math.hypot(a.x-b.x,a.y-b.y)<a.r+b.r-6)c++;}return c;}
function play(n,acts,maxK){T.startLevel(n,true);let k=0,done=false,ov=0,maxOv=0;
 while(!T.lvDone&&k<(maxK||20000)){T.sayQ.length=0;T.modal=null;T.update(0.05);if(k%60==0){T.draw();const o=overlaps();ov+=o;maxOv=Math.max(maxOv,o);}k++;
  if(acts&&!done&&T.I&&T.I.key==='disc'&&T.I.f.discT0&&T.simT-T.I.f.discT0>4){done=true;T.openQR(T.I.a.B);for(const a of acts)T.act(a);T.closeQR();}
  if(k%300==0){const st=T.lvl.stops[T.errand.i];if(st){const p=T.stopPos(st);T.player.x=p.x-30;T.player.y=p.y;T.setWalk(p);}}}
 if(T.lvDone)document.getElementById('dSkip').onclick&&document.getElementById('dSkip').onclick();
 const r=T.results['L'+n];console.log('L'+n,'done',T.lvDone,'steps',k,T.fmt(T.cmin()),'|',r&&r.main&&r.main.outcome,'| ramp',r&&r.main&&r.main.ramp,'|',r&&r.main&&r.main.recourse,'| inc',r&&r.n_inc,'| overlap samples',ov,'max',maxOv,'| peds',T.peds.length,'incident still',T.I&&T.I.key,T.I&&T.I.i);}
for(const n of [1,2,3,4,5,6])play(n,n===3?['yield','escalate']:null);
