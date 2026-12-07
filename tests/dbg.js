eval(require('fs').readFileSync('run5.js','utf8').split('for(const n of')[0]);
function dbg(n,steps){T.startLevel(n,true);for(let k=0;k<steps;k++){T.sayQ.length=0;T.modal=null;T.update(0.05);}
 console.log('L'+n,'beat',T.I&&T.I.i,JSON.stringify(T.I&&T.I.f));for(const [k,r] of Object.entries(T.I.a)){if(Array.isArray(r)){r.forEach(c=>console.log('  crowd',c.kind,Math.round(c.x),Math.round(c.y),'path',c.path.length,c.path[0]&&JSON.stringify(c.path[0]),'blk',c.blk&&c.blk.toFixed(1)));continue;}console.log(' ',k,r.name||r.kind,Math.round(r.x),Math.round(r.y),'path',r.path.length,r.path[0]?JSON.stringify(r.path[0]):'','blk',(r.blk||0).toFixed(1),r.ov&&r.ov[0],r.pill&&r.pill[0]);}}
dbg(4,3000);dbg(5,3000);
