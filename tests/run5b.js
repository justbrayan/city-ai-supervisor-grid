eval(require('fs').readFileSync('run5.js','utf8').split('for(const n of')[0]);
T.mode='sandbox';
for(const [lv,keys] of [[1,['proto','disc','cluster','pedrow']],[2,['base','disc','cluster']],[4,['disc','proto']],[5,['disc','cluster']],[6,['cluster','surge','disc','base']],[3,['surge']]]){T.loadLevel(lv);
 for(const k of keys){T.startIncident(k);let n=0,acted=false;while(T.I&&n<8000){T.sayQ.length=0;T.modal=null;T.update(0.05);n++;if(T.I&&T.I.key==='disc'&&T.I.f.discT0&&!acted){acted=true;T.openQR(T.I.a.B);T.act('escalate');T.closeQR();}}
  console.log('L'+lv,k,T.I?'STUCK at beat '+T.I.i:'ok in '+(n*0.05).toFixed(0)+'s');if(T.I){T.loadLevel(lv);}}}
T.mode='campaign';T.startLevel(6,true);const seen={};for(let i=0;i<20*300;i++){T.sayQ.length=0;T.modal=null;T.update(0.05);if(T.I)seen[T.I.key]=(seen[T.I.key]||0)+1;}console.log('L6 live 5min seen',Object.keys(seen).join(','),'still',T.I&&T.I.key,T.I&&T.I.i);
