const fs=require('fs');const html=fs.readFileSync('/home/claude/sidewalk/v3.html','utf8');
let src=html.split('<script>')[1].split('</script>')[0];
const els={};function el(){return {style:{},classList:{add(){},remove(){},toggle(){}},children:[],dataset:{},textContent:'',innerHTML:'',value:'',addEventListener(){},focus(){},querySelector(){return el()},getContext(){return new Proxy({},{get:(t,k)=>k==='measureText'?()=>({width:10}):(()=>{}),set:()=>true})},getBoundingClientRect(){return{left:0,top:0,width:1280,height:720}}};}
global.document={getElementById:id=>els[id]||(els[id]=el()),querySelectorAll:()=>[]};
global.window={devicePixelRatio:1,addEventListener(){}};global.performance={now:()=>0};global.requestAnimationFrame=()=>{};global.navigator={};
src+=`;global.T={launch,update,get I(){return I},act,openQR,setMode,results,closeDlg,get robots(){return robots},get liveStats(){return liveStats},get simT(){return simT},get player(){return player},get safety(){return safety},get score(){return score},get sayQ(){return sayQ},get choices(){return choices},get qrReply(){return qrReply},get keys(){return keys}};`;
eval(src);
function run(k,acts){T.closeDlg();T.launch(k);let n=0,done=false;while(T.I&&n<40000){T.update(0.05);n++;
 if(acts&&!done&&T.I&&T.I.key==='disc'&&T.I.f.discT0&&T.simT-T.I.f.discT0>4){done=true;T.openQR(T.I.a.B);for(const a of acts){T.act(a);console.log('   ',a,'->',T.qrReply.v);}}}
 const r=T.results[k];console.log(k,acts||'','ramp',r.ramp,'wait',r.wait,'jam',r.jam,'|',r.outcome,'|',r.recourse,'| score',r.score,r.choices);}
run('base');run('proto');run('disc',['yield']);run('disc',['nothing','escalate']);run('disc',['escalate']);run('disc');run('cluster');
T.closeDlg();T.launch('proto');T.player.x=500;T.player.y=450;T.update(0.05);console.log('jaywalk: safety',T.safety,'y',T.player.y,'queued msgs',T.sayQ.length,'score',T.score);
T.closeDlg();T.setMode('live');for(let i=0;i<20*600;i++)T.update(0.05);console.log('live incidents',T.liveStats.n);
T.closeDlg();T.launch('proto');T.player.x=500;T.player.y=350;T.keys.s=true;for(let i=0;i<20;i++)T.update(0.05);T.keys.s=false;console.log('jaywalk by keys: safety',T.safety,'y',Math.round(T.player.y),'score',T.score);
