const fs=require('fs');const html=fs.readFileSync('/home/claude/sidewalk/v2.html','utf8');
let src=html.split('<script>')[1].split('</script>')[0];
const els={};function el(){const o={style:{},classList:{add(){},remove(){},toggle(){}},children:[],dataset:{},textContent:'',innerHTML:'',value:'',addEventListener(){},focus(){},querySelector(){return el()},getContext(){return new Proxy({},{get:(t,k)=>k==='measureText'?()=>({width:10}):(()=>{}),set:()=>true})},getBoundingClientRect(){return{left:0,top:0,width:1280,height:720}}};return o;}
global.document={getElementById:id=>els[id]||(els[id]=el()),querySelectorAll:()=>[]};
global.window={devicePixelRatio:1,addEventListener(){}};global.performance={now:()=>0};global.requestAnimationFrame=()=>{};global.navigator={};
src+=`;global.T={launch,update,get I(){return I},act,openQR,setMode,results,get modal(){return modal},closeDlg,get robots(){return robots},get liveStats(){return liveStats},get simT(){return simT}};`;
eval(src);
function run(k,opt={}){T.closeDlg();T.launch(k);let n=0;while(T.I&&n<40000){T.update(0.05);n++;
 if(opt.act&&T.I&&T.I.key==='disc'&&T.I.f.discT0&&!T.I.f.repT&&T.simT-T.I.f.discT0>4){T.openQR(T.I.a.B);T.act(opt.act);}}
 console.log(k,JSON.stringify(opt),'steps',n,'res',JSON.stringify(T.results[k]&&{ramp:T.results[k].ramp,wait:T.results[k].wait,jam:T.results[k].jam,outcome:T.results[k].outcome,rec:T.results[k].recourse}));}
run('base');run('proto');run('disc',{act:'ramp'});run('disc',{act:'escalate'});run('disc');run('cluster');
T.closeDlg();T.setMode('live');for(let i=0;i<20*600;i++)T.update(0.05);console.log('live incidents',T.liveStats.n,'robots',T.robots.length);
