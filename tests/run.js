const fs=require('fs');const html=fs.readFileSync('/home/claude/sidewalk/index.html','utf8');
let src=html.split('<script>')[1].split('</script>')[0];
const els={};function el(){return new Proxy({style:{},classList:{add(){},remove(){},toggle(){}},children:[],dataset:{},textContent:'',innerHTML:'',value:'',addEventListener(){},getContext(){return new Proxy({},{get:(t,k)=>k==='measureText'?()=>({width:10}):(()=>{}) ,set:()=>true})},getBoundingClientRect(){return{left:0,top:0,width:1000,height:560}}},{get:(t,k)=>k in t?t[k]:undefined,set:(t,k,v)=>{t[k]=v;return true}})}
global.document={getElementById:id=>els[id]||(els[id]=el()),querySelectorAll:()=>[]};
global.window={devicePixelRatio:1};global.performance={now:()=>0};global.requestAnimationFrame=()=>{};global.navigator={};
src+=`;global.T={reset,update:(d)=>update(d),get S(){return S},act,setFs:v=>failsafe=v,get B(){return B},results};`;
eval(src);
function run(s,opts={}){T.setFs(!!opts.fs);T.reset(s);let n=0;while(!T.S.ended&&n<20000){T.update(0.05);n++;
 if(opts.report&&T.B.status==='disc'&&!T.S.f.reported&&T.S.f.discT>3)T.act('B','ramp');}
 console.log(s,JSON.stringify(opts),'ended',T.S.ended,'t',T.S.t.toFixed(1),JSON.stringify(T.results[s]));}
run('A');run('B');run('C',{report:1});run('C',{report:1,fs:1});run('C');
