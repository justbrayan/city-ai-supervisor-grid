const fs=require('fs');const html=fs.readFileSync('/home/claude/sidewalk/v4.html','utf8');
let src=html.split('<script>')[1].split('</script>')[0];
const els={};function el(){return {style:{},classList:{add(){},remove(){},toggle(){}},children:[],dataset:{},textContent:'',innerHTML:'',value:'',addEventListener(){},focus(){},querySelector(){return el()},getContext(){return new Proxy({},{get:(t,k)=>k==='measureText'?()=>({width:10}):(()=>{}),set:()=>true})},getBoundingClientRect(){return{left:0,top:0,width:1280,height:720}}};}
global.document={getElementById:id=>els[id]||(els[id]=el()),querySelectorAll:()=>[]};
global.window={devicePixelRatio:1,addEventListener(){}};global.performance={now:()=>0};global.requestAnimationFrame=()=>{};global.navigator={};
src+=`;global.T={startLevel,startIncident,update,draw,get I(){return I},act,openQR,closeQR,results,get lvl(){return lvl},get lvDone(){return lvDone},get errand(){return errand},set modal(v){modal=v},get sayQ(){return sayQ},get player(){return player},stopPos,get simT(){return simT},cmin,fmt,get choices(){return choices},get score(){return score},get robots(){return robots},get npcs(){return npcs},setWalk(p){walkTo={x:p.x,y:p.y}}};`;
eval(src);
function play(n,acts){T.startLevel(n);T.modal=null;T.startIncident(T.lvl.scn);let k=0,done=false,stopsT=0;
 while(!T.lvDone&&k<60000){T.sayQ.length=0;T.modal=null;T.update(0.05);if(k%40==0)T.draw();k++;
  if(acts&&!done&&T.I&&T.I.key==='disc'&&T.I.f.discT0&&T.simT-T.I.f.discT0>4){done=true;T.openQR(T.I.a.B);for(const a of acts){T.act(a);}T.closeQR();}
  if(k==600||k==900){const st=T.lvl.stops[T.errand.i];if(st){const p=T.stopPos(st);T.player.x=p.x-20;T.player.y=p.y;T.setWalk(p);}}
 }
 if(T.lvDone)document.getElementById('dSkip').onclick();const r=T.results['L'+n];console.log('L'+n,'done',T.lvDone,'steps',k,'clock',T.fmt(T.cmin()),'| late',r&&r.late,'|',r&&r.main&&r.main.outcome,'| ramp',r&&r.main&&r.main.ramp,'|',r&&r.main&&r.main.recourse,'| inc',r&&r.n_inc,'| choices',r&&r.choices);}
play(1);play(2);play(3,['yield','escalate']);play(3,['escalate']);play(4);
// L3 no action: should NOT resolve
T.startLevel(3);T.modal=null;T.startIncident('disc');for(let i=0;i<20*150;i++){T.sayQ.length=0;T.modal=null;T.update(0.05);}console.log('L3 no action after 150s: incident still active',!!T.I,'wheel state',T.I&&T.I.a.W&&T.I.a.W.state,'help',T.I&&T.I.f.help);
T.startLevel(4);T.modal=null;T.startIncident('cluster');let seen={};for(let i=0;i<20*240;i++){T.sayQ.length=0;T.modal=null;T.update(0.05);if(T.I)seen[T.I.key]=(seen[T.I.key]||0)+1;if(i%50==0)T.draw();}
console.log('L4 4 min: incident types seen',Object.keys(seen).join(','),'robots now',T.robots.length,'npcs',T.npcs.length,'clock',T.fmt(T.cmin()));
