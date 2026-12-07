import re,sys
p='/home/claude/sidewalk/v3.html';s=open(p).read()
def R(old,new,cnt=1):
    global s
    n=s.count(old)
    if n!=cnt: sys.exit(f'COUNT {n} for: {old[:70]}')
    s=s.replace(old,new)
# CSS
R('</style>','''.hud{display:flex;flex-wrap:wrap;gap:8px;align-items:center;justify-content:space-between;margin-top:10px;background:#1c2230;color:#fff;border-radius:12px;padding:9px 12px}
#objective{font-weight:700;font-size:14.5px;flex:1 1 380px}
.badges{display:flex;gap:6px;flex-wrap:wrap;align-items:center}
.badge{background:#2b3345;border-radius:9px;padding:5px 9px;font-size:12.5px;font-weight:700;white-space:nowrap}
.badge b{color:#7ef0d4}.badge.bad b{color:#fca5a5}
#statusLine{margin-top:6px;font-size:13.5px;font-weight:700;color:#92400e;min-height:19px}
#banner{flex-direction:column;align-items:stretch}
#banner .cont{align-self:flex-end;margin-top:10px;border:0;border-radius:10px;padding:10px 16px;font:inherit;font-weight:800;font-size:15px;cursor:pointer;background:#fff;color:#1c2230;box-shadow:0 2px 6px rgba(0,0,0,.25)}
.tbtn{display:flex;flex-direction:column;align-items:center;justify-content:center;min-width:88px;height:74px;border-radius:12px;border:2px solid var(--line);background:#fff;cursor:pointer;font:inherit;color:var(--ink)}
.tbtn b{font-size:26px;line-height:1}.tbtn span{font-size:11.5px;color:var(--mut);margin-top:5px}
.tbtn:hover{border-color:#7c3aed}.tbtn.on{background:#7c3aed;border-color:#7c3aed;color:#fff}.tbtn.on span{color:#ede9fe}
.mini{width:100%;font-size:13.5px;margin:10px 0}.mini td,.mini th{padding:7px 8px}
.verdict{font-weight:800;font-size:15px;margin-bottom:4px}
.reply.info{background:#eff6ff;border-color:#bfdbfe}
.act:disabled{opacity:.4;cursor:default}
.btn:disabled{opacity:.4;cursor:default}
</style>''')
# HTML
R('<button class="btn" id="stepBtn" title="Run until the next turning point, then pause">⏭ Step to next turning point</button>','')
R('<div class="stagewrap" id="stage">','''<div class="hud"><div id="objective">🎯 Objective: walk to the café ☕ (bottom right) using the crosswalk. Watch the curb ramp: if a robot blocks someone, scan it and pick the right fix.</div>
    <div class="badges"><span class="badge" id="bAcc"></span><span class="badge" id="bSafe"></span><span class="badge" id="bCh"></span><span class="badge" id="bTrust"></span><button class="btn" id="againBtn" style="padding:5px 10px">↺ Walk again</button></div></div>
    <div id="statusLine"></div>
    <div class="stagewrap" id="stage">''')
R('<span class="stepno" id="stepNo"></span></div>','<span class="stepno" id="stepNo"></span><button class="cont" id="contBtn">Tap / Click to Continue → <span style="opacity:.55;font-weight:600">(Space)</span></button></div>')
R('to walk · click the ground to walk there · click a robot or press <kbd>E</kbd> nearby to scan its QR','to walk · click the ground to walk there · click a robot or press <kbd>E</kbd> to scan its QR · <kbd>Space</kbd> continue / pause')
# globals
R("let cam={z:1,zt:1,cx:W/2,cy:H/2,fx:W/2,fy:H/2,hold:0};","let cam={z:1,zt:1,cx:W/2,cy:H/2,fx:W/2,fy:H/2,hold:0};\nlet score=100,safety=0,choices={ok:0,bad:0},ratings=[],sayQ=[],honk=null,trip={t0:0,n:0,done:0},prevRoad=false,qrDone=false;")
# walkable: road allowed for player (consequences handled separately)
R("return (top&&!bikes)||cross||bot;}","return (top&&!bikes)||cross||bot||(y>356&&y<606);}")
# player checks
R(" for(const r of robots){const dx=player.x-r.x,dy=player.y-r.y,d=Math.hypot(dx,dy),m=16+26;if(d<m&&d>0.01){const px=r.x+dx/d*m,py=r.y+dy/d*m;if(walkable(px,py)){player.x=px;player.y=py;}else{player.x=ox;player.y=oy;}}}\n}",
""" for(const r of robots){const dx=player.x-r.x,dy=player.y-r.y,d=Math.hypot(dx,dy),m=16+26;if(d<m&&d>0.01){const px=r.x+dx/d*m,py=r.y+dy/d*m;if(walkable(px,py)){player.x=px;player.y=py;}else{player.x=ox;player.y=oy;}}}
 checkPlayer();
}
function sigWalk(){return (simT%22)<13;}
function addScore(d){score=Math.max(0,Math.min(100,score+d));}
function checkPlayer(){
 const inRoad=player.y>366&&player.y<598,inCross=player.x>822&&player.x<898;
 if(inRoad&&(!inCross||(!sigWalk()&&!prevRoad)))nearMiss(inCross);else prevRoad=inRoad;
 if(player.x>1120&&player.y>628)arrived();
 if(I&&I.key==='disc'&&I.a.B&&I.a.B.status==='disc'&&!I.f.help){const d=Math.hypot(player.x-RAMP.x,player.y-RAMP.y);if(d<170)I.f.near=1;else if(I.f.near&&d>320&&!I.f.walked){I.f.walked=1;addScore(-10);say('warn',`You walked past the blocked ramp without helping. The wheelchair user is still stuck in the road (${Math.round(simT-I.f.discT0)} s and counting). Accessibility −10.`);log('You walked past the blocked ramp','danger');}}
}
function nearMiss(onCross){safety++;addScore(-5);player.y=player.y<480?348:614;walkTo=null;keys={};prevRoad=false;
 const car=amb.cars.reduce((a,c)=>Math.abs(c.x-player.x)<Math.abs(a.x-player.x)?c:a);honk={x:car.x,y:car.y,t:2.5};horn();
 say('danger',onCross?'🚗 HONK! Unsafe crossing: the pedestrian light is red. You were pushed back to the curb. Wait for the green 🚶 signal.':'🚗 HONK! Unsafe crossing! Cars do not yield outside crosswalks. You were pushed back to the curb. Cross at the crosswalk next to the curb ramp.');log('Near miss: you stepped into traffic','danger');}
function horn(){try{const A=window.AudioContext||window.webkitAudioContext;if(!A)return;const a=horn.ac||(horn.ac=new A());const o=a.createOscillator(),g=a.createGain();o.type='square';o.frequency.value=392;g.gain.value=.05;o.connect(g);g.connect(a.destination);o.start();o.stop(a.currentTime+.45);}catch(e){}}
function arrived(){if(trip.done)return;trip.done=1;trip.n++;say('ok',`☕ You reached the café! Trip time ${Math.round(simT-trip.t0)} s · safety warnings ${safety} · good choices ${choices.ok}, wrong choices ${choices.bad}. The scene keeps running. Click "↺ Walk again" to start another trip.`);log('You reached the café','ok');}""")
# say system
R("function banner(kind,txt){if(!txt){$('banner').classList.remove('show');return;}$('banner').className='show '+kind;$('bannerTxt').textContent=txt;}",
"""function banner(kind,txt){if(!txt){sayQ=[];hideSay();return;}say(kind,txt);}
function say(kind,txt){sayQ.push([kind,txt]);}
function showSay(){const q=sayQ.shift();modal='say';$('banner').className='show '+q[0];$('bannerTxt').textContent=q[1];}
function hideSay(){$('banner').classList.remove('show');if(modal==='say')modal=null;}
function contSay(){hideSay();cv.focus();}
function status(t){$('statusLine').textContent=t||'';}""")
# disc: remove remote countdown
R("   if(I.f.remoteT!=null&&!I.f.help){I.f.remoteT-=dt;banner('warn',`City Grid is trying to reach Robot B remotely… ${Math.ceil(I.f.remoteT)} s`);if(I.f.remoteT<=0){log('No answer from B-04. Sending a city worker','danger');dispatch();}}\n","")
R(" if(b.bt&&!(I.key==='disc'&&I.i===2))banner(b.bk,b.bt);\n if(I.key==='disc'&&I.i===2)banner('info','Robot B is heading for the curb ramp…');",
  " if(b.bt&&!(I.key==='disc'&&I.i===2))say(b.bk,b.bt);\n if(I.key==='disc'&&I.i===2)status('Robot B is heading for the curb ramp…');")
# endIncident
R("ramp:Math.round(m.ramp+m.extra),wait:Math.round(m.wait)","ramp:Math.round(m.ramp+m.extra+(m.pen||0)),wait:Math.round(m.wait+(m.pen||0))")
R("log('📋 '+res.receipt,'ok');banner('ok','📋 '+res.receipt);","log('📋 '+res.receipt,'ok');status('');res.score=score;res.choices=`✅${choices.ok} ❌${choices.bad}`;res.safety=safety;")
R("renderLive();showTrustToast(k,res);liveNext=simT+8+Math.random()*8;}","renderLive();showTrust(k,res);liveNext=simT+8+Math.random()*8;}")
# wheelchair wait consequences in update
R(" robots.forEach(r=>updRobot(r,dt));npcs.forEach(n=>step(n,dt));updPlayer(dt);",
""" if(I&&I.a.W&&I.a.W.state==='wait'){const w=I.a.W;I.f.wt=(I.f.wt||0)+dt;pill(w,`PATH BLOCKED! ${Math.floor(I.f.wt+(I.m.pen||0))} s`,'red');I.f.acc=(I.f.acc||0)+dt;if(I.f.acc>2){I.f.acc=0;addScore(-1);}
  for(const x of [15,30,45,60,90])if(I.f.wt>=x&&!(I.f.ms||(I.f.ms={}))[x]){I.f.ms[x]=1;status(`♿ The wheelchair user has been waiting ${x} s in the road… Accessibility score ${score}/100`);log(`Wheelchair user waiting ${x} s`,'danger');}}
 robots.forEach(r=>updRobot(r,dt));npcs.forEach(n=>step(n,dt));updPlayer(dt);""")
# cars obey signal
R("if(!(cw&&ahead))c.x+=c.v*dt;","if(!((cw||sigWalk())&&ahead))c.x+=c.v*dt;")
# drawing: cafe, signal, honk, bubble
R(" drawZones();\n amb.walk"," drawCafe();drawSignal();drawZones();\n amb.walk")
R("  drawPill(n.x,n.y-60,n.pill);});","  drawPill(n.x,n.y-60,n.pill);if(n.state==='wait'){ctx.fillStyle='#fff';rr(n.x+26,n.y-34,124,28,10);ctx.fill();ctx.strokeStyle='#dc2626';ctx.lineWidth=2;ctx.stroke();txt('Path blocked! 😠',n.x+88,n.y-15,{s:13.5,b:1,a:'center',c:'#b91c1c'});}});")
R(" pulses.forEach(q=>{"," if(honk&&honk.t>0){ctx.fillStyle='#dc2626';rr(honk.x-46,honk.y-48,92,28,8);ctx.fill();txt('HONK!',honk.x,honk.y-28,{s:17,b:1,a:'center',c:'#fff'});}\n pulses.forEach(q=>{")
R("function nearestRobot(max){","""function drawCafe(){ctx.fillStyle='#7c4a2d';ctx.fillRect(1120,612,150,104);for(let i=0;i<6;i++){ctx.fillStyle=i%2?'#fff':'#16a34a';ctx.fillRect(1120+i*25,612,25,16);}txt('☕ Café 咖啡',1195,664,{s:17,b:1,a:'center',c:'#fff'});
 if(!trip.done){const pr=(simT*1.5)%1;ctx.strokeStyle=`rgba(250,204,21,${1-pr})`;ctx.lineWidth=4;ctx.beginPath();ctx.arc(1195,672,30+pr*30,0,7);ctx.stroke();ctx.fillStyle='#facc15';rr(1128,688,134,22,6);ctx.fill();txt('YOUR DESTINATION',1195,704,{s:12,b:1,a:'center',c:'#1c2230'});}}
function drawSignal(){const g=sigWalk(),left=Math.ceil(g?13-simT%22:22-simT%22);[[928,322],[928,640]].forEach(([x,y])=>{ctx.fillStyle='#111827';rr(x-6,y-20,64,40,9);ctx.fill();ctx.fillStyle=g?'#22c55e':'#ef4444';ctx.beginPath();ctx.arc(x+12,y,12,0,7);ctx.fill();txt(g?'🚶':'✋',x+12,y+5,{s:13,a:'center',c:'#fff'});txt(left+'s',x+40,y+5,{s:13,b:1,a:'center',c:g?'#86efac':'#fca5a5'});});}
function nearestRobot(max){""")
# QR buttons & what-you-can-do line
R("<div class=\"line\"><span class=\"ic\">✋</span><div><b>What you can do</b>${g?'Tap one. The City Grid answers within seconds.':'Nothing here can reach this robot.'}</div></div>\n <button class=\"act a1\" onclick=\"act('yield')\">Request Immediate Yield</button>\n <button class=\"act a2\" onclick=\"act('ramp')\">Report Curb Ramp Blocked</button>\n <button class=\"act a3\" onclick=\"act('escalate')\">Escalate to Public Security</button>\n ${qrReply?`<div class=\"reply ${qrReply.bad?'bad':''}\">${qrReply.text}</div>`:''}",
"<div class=\"line\"><span class=\"ic\">✋</span><div><b>What you can do</b>${g?'Pick the right fix for what you see. Wrong choices cost people time.':'Nothing here can reach this robot.'}</div></div>\n <button class=\"act a1\" ${qrDone?'disabled':''} onclick=\"act('yield')\">🚦 Request Yield / Clear the Ramp</button>\n <button class=\"act a3\" ${qrDone?'disabled':''} onclick=\"act('escalate')\">🚨 Escalate to Public Security</button>\n <button class=\"act a2\" ${qrDone?'disabled':''} onclick=\"act('nothing')\">👍 It's fine: Do Nothing / False Alarm</button>\n ${qrReply?`<div class=\"reply ${qrReply.v}\"><div class=\"verdict\">${{ok:'✅ Right call',bad:'❌ Wrong choice',info:'ℹ️ Note'}[qrReply.v]}</div>${qrReply.text}</div>`:''}")
R("function openQR(r){qrRobot=r;qrReply=null;","function openQR(r){qrRobot=r;qrReply=null;qrDone=false;")
# replace act()
a=s.index('function act(kind){');b=s.index('/* ---------- trust check ---------- */')
s=s[:a]+r'''function act(kind){
 const r=qrRobot;if(!r||qrDone)return;const co=CO[r.co];
 if(!gridOn()){qrReply={v:'info',text:`Not available. Without a city system this robot doesn't take requests from the public. ${co} hotline: 9:00–18:00, average wait 12 min.`,receipt:'No record created. Nobody is responsible on paper.'};log('You tried to contact '+r.name+': no way to reach it','danger');renderQR();return;}
 liveStats.rep++;renderLive();
 const no=I?I.no:++incNo;const t=(r.ov||r.pill||[''])[0];const frozen=r.status==='disc';
 if(frozen&&I&&!I.f.repT)I.f.repT=simT;
 const jam=/JAMMED|STUCK/.test(t);
 const yielding=r.yieldT>0||r.status==='yield'||r.status==='hold'||/YIELDING|HOLDING|WAITING|BACKING|DETOUR/.test(t);
 const near=Math.hypot(r.x-RAMP.x,r.y-RAMP.y)<120||Math.hypot(r.x-player.x,r.y-player.y)<170;
 const wrong=m=>{choices.bad++;addScore(-5);if(I){I.m.pen=(I.m.pen||0)+15;}qrReply={v:'bad',text:m+' <b>+15 s delay penalty</b> for people waiting. Try again.',receipt:`Logged to City Grid • Incident #${no} • Your report was reviewed`};log('Wrong choice on '+r.name+' (+15 s delay)','danger');};
 const right=(m,rc)=>{choices.ok++;qrDone=true;qrReply={v:'ok',text:m,receipt:rc};};
 const info=m=>{qrReply={v:'info',text:m};};
 if(r.status==='manual')info('A city worker is already moving this robot. Nothing else to do.');
 else if(frozen){
  if(kind==='escalate'){if(I&&I.key==='disc'&&!I.f.help)dispatch();right(`Correct. Robot ${r.name} lost its signal and can't move on its own, so a human has to come. A city grid worker (网格员) is on the way. Close this screen to watch.`,`Logged to City Grid • Incident #${no} • ${co} responsible • Public Security notified`);log('You escalated the frozen robot: city worker sent','ok');}
  else if(kind==='yield')wrong(`Wrong action: Robot ${r.name} lost its signal, so it can't hear requests and can't move on its own. Public Security escalation is required.`);
  else wrong(`Wrong action: this is not a false alarm. Robot ${r.name} is frozen on the curb ramp and someone is stuck in the road.`);
 }else if(jam){
  if(kind==='nothing')right(`Right call. The City Grid has already spotted the jam and is sorting the robots out. Close this screen to watch.`,`Logged to City Grid • Incident #${no} • Under Grid control`);
  else if(kind==='escalate')wrong(`Unnecessary escalation: the City Grid is already resolving this jam. A city worker isn't needed.`);
  else info(`Your yield request was added, but the Grid is already moving these robots.`);
 }else if(yielding){
  if(kind==='nothing')right(`Right call. Robot ${r.name} is already following the rules (${(t||'yielding').toLowerCase()}). No action needed.`,`Logged to City Grid • Incident #${no} • No fault`);
  else if(kind==='escalate')wrong(`Unnecessary escalation: Robot ${r.name} was already yielding. Sending a city worker wastes public resources.`);
  else info(`Robot ${r.name} is already yielding. No extra action needed, so "Do Nothing" was the better pick.`);
 }else{
  if(kind==='yield'&&near){r.yieldT=6;right(`Done. Robot ${r.name} is stopping for 6 seconds to let you pass. Close this screen to watch.`,`Logged to City Grid • Incident #${no} • Request granted, no fault`);log(`You asked ${r.name} to yield. It stopped`,'ok');}
  else if(kind==='yield')info(`Robot ${r.name} is far from you and the ramp, so there's nothing to yield to. Request logged.`);
  else if(kind==='escalate')wrong(`Unnecessary escalation: Robot ${r.name} is on its registered route and breaking no rules.`);
  else right(`Right call. Robot ${r.name} is moving normally on its registered route.`,`Logged to City Grid • Incident #${no} • No fault`);
 }
 renderQR();renderHUD();
}

'''+s[b:]
# trust widget
a=s.index('function rateHTML(sel)');b=s.index('function closeDlg()')
s=s[:a]+r'''function cmpTable(k,res){
 const P=results.proto,B=results.base;let rows;
 if(k==='base')rows=[['Curb ramp blocked',`<b>${res.ramp} s</b> (your run)`,P?P.ramp+' s':'0 s'],['Wheelchair user','<b>gave up, rode in the bike lane</b>','crossed with no wait']];
 else if(k==='cluster')rows=[['Narrow stretch jammed','~120 s (our estimate)',`<b>${res.jam} s</b> (your run)`]];
 else if(k==='pedrow')rows=[['Pedestrian at the ramp','robot may push past','<b>went first, 0 s wait</b>']];
 else rows=[['Curb ramp blocked',(B?B.ramp:101)+' s',`<b>${res.ramp} s</b> (your run)`],['Wheelchair user waited',B?'gave up after '+B.wait+' s':'gave up, bike lane',`<b>${res.wait} s</b>`]];
 if(k==='disc')rows.push(['Who fixed it','nobody: no one to call',res.recourse]);
 return `<table class="mini"><tr><th></th><th>Without the protocol</th><th>With the protocol</th></tr>${rows.map(r=>`<tr><th>${r[0]}</th><td>${r[1]}</td><td>${r[2]}</td></tr>`).join('')}</table>`;
}
function showTrust(k,res){
 modal='dlg';paused=true;updBtns();let sel=null;
 $('dlg').innerHTML=`<h3>Incident over: ${SC[k].name.replace(/^\d · /,'')}</h3>
 <div class="small">🧾 ${res.receipt}</div>
 ${cmpTable(k,res)}
 <div class="small">This run: accessibility ${res.score}/100 · your choices ${res.choices} · safety warnings ${res.safety}</div>
 <p style="margin:14px 0 6px;font-weight:800;font-size:17px">How much do you trust delivery robots to share this sidewalk safely after what just happened?</p>
 <div class="rate">${[['1','Not at all'],['2','A little'],['3','Somewhat'],['4','Mostly'],['5','Completely']].map(([n,l])=>`<button class="tbtn" data-n="${n}"><b>${n}</b><span>${l}</span></button>`).join('')}</div>
 <div id="selTxt" style="font-weight:800;min-height:22px;color:#6b7280">Pick a number from 1 to 5.</div>
 <div style="display:flex;gap:8px;margin-top:12px;flex-wrap:wrap"><button class="btn pri big" id="dSubmit" disabled>Submit & Continue →</button><button class="btn" id="dSkip">Skip rating</button></div>`;
 $('dlgOv').classList.add('show');
 $('dlg').querySelector('.rate').onclick=e=>{const b=e.target.closest('.tbtn');if(!b)return;sel=b.dataset.n;[...e.currentTarget.children].forEach(x=>x.classList.toggle('on',x===b));$('selTxt').textContent=`You selected: ${sel}/5. Click Submit to save it.`;$('selTxt').style.color='#7c3aed';$('dSubmit').disabled=false;};
 $('dSubmit').onclick=()=>{if(!sel)return;ratings.push({k,n:sel});if(results[k])results[k].trust=sel;liveRatings.push({k,n:sel});renderCompare();renderHUD();after(`✓ Your rating of ${sel}/5 was saved.`);};
 $('dSkip').onclick=()=>after('Rating skipped.');
 function after(msg){if(mode==='sandbox'){const nxt={base:'proto',proto:'disc',disc:'cluster',cluster:'base'}[k];
   $('dlg').innerHTML=`<h3>${msg}</h3><div class="small">Session trust so far: ${ratings.length?(ratings.reduce((x,y)=>x+ +y.n,0)/ratings.length).toFixed(1)+'/5 from '+ratings.length+' rating(s)':'no ratings yet'}</div><div style="display:flex;gap:8px;margin-top:14px;flex-wrap:wrap"><button class="btn pri big" id="dNext">Next: ${SC[nxt].name} →</button><button class="btn" id="dReplay">↺ Replay this one</button><button class="btn" id="dClose">Stay here</button></div>`;
   $('dNext').onclick=()=>{closeDlg();launch(nxt);};$('dReplay').onclick=()=>{closeDlg();launch(k);};$('dClose').onclick=closeDlg;}
  else{closeDlg();paused=false;updBtns();say('ok',msg+' The street keeps going. Another incident will happen soon.');}}
}
'''+s[b:]
# HUD render
R("function renderLive(){","function renderHUD(){$('bAcc').innerHTML=`♿ Accessibility <b>${score}</b>/100`;$('bAcc').classList.toggle('bad',score<80);$('bSafe').innerHTML=`⚠ Safety warnings <b>${safety}</b>`;$('bSafe').classList.toggle('bad',safety>0);$('bCh').innerHTML=`Your choices ✅<b>${choices.ok}</b> ❌<b>${choices.bad}</b>`;$('bCh').classList.toggle('bad',choices.bad>0);const a=ratings.length?(ratings.reduce((x,y)=>x+ +y.n,0)/ratings.length).toFixed(1):'–';$('bTrust').innerHTML=`⭐ Session trust <b>${a}</b>${ratings.length?'/5 ('+ratings.length+')':''}`;}\nfunction renderLive(){")
# resetWorld
R("function resetWorld(){robots=[];npcs=[];I=null;pulses=[];banner();","function resetWorld(){robots=[];npcs=[];I=null;pulses=[];banner();score=100;safety=0;choices={ok:0,bad:0};trip={t0:simT,n:0,done:0};prevRoad=false;honk=null;status('');")
# controls
R("$('stepBtn').onclick=()=>{if(!I){launch(scnKey);}stepMode=true;paused=false;updBtns();cv.focus();};\n","$('contBtn').onclick=contSay;\n$('againBtn').onclick=()=>{player={x:300,y:235};walkTo=null;trip={t0:simT,n:trip.n,done:0};toast('New trip: walk to the café ☕');cv.focus();};\n")
R(" if(modal)return;\n if(['arrowup'"," if(modal==='say'&&(k===' '||k==='enter')){e.preventDefault();contSay();return;}\n if(modal)return;\n if(['arrowup'")
# loop
R(" if(cam.hold>0){cam.hold-=dt;if(cam.hold<=0)cam.zt=1;}"," if(!paused&&!modal&&cam.hold>0){cam.hold-=dt;if(cam.hold<=0)cam.zt=1;}\n if(honk&&honk.t>0)honk.t-=dt;\n if(!modal&&sayQ.length)showSay();")
R("renderSide();if(mode==='live')","renderSide();renderHUD();if(mode==='live')")
# welcome briefing
a=s.index("$('dlg').innerHTML=`<h3>Welcome to the sidewalk 👋</h3>");b=s.index("modal='dlg';$('dlgOv').classList.add('show');")
s=s[:a]+r'''$('dlg').innerHTML=`<h3>Mission briefing 🗺</h3>
<p style="font-size:15px;margin:6px 0"><b>Who you are:</b> a pedestrian in Jing'an, Shanghai, at lunch rush. The sidewalk is shared with delivery robots from competing companies (Company A, Company B…) that don't talk to each other.</p>
<p style="font-size:15px;margin:6px 0"><b>Your goal:</b> walk to the <b>café ☕ (bottom right)</b> by using the <b>crosswalk</b> next to the curb ramp. On the way, watch how robots share space with people like the <b>wheelchair user</b>. If a robot blocks the path, <b>scan its QR code</b> and choose the right fix. Wrong choices and unsafe crossings have consequences.</p>
<div class="cmpline"><b>Walk:</b> W A S D or arrow keys, or click the ground · <b>Scan a robot:</b> click it, or walk close and press <b>E</b> · <b>Continue / pause:</b> Space</div>
<p style="font-size:14px;margin:6px 0"><b>🧪 Sandbox:</b> play four scenarios one at a time (no protocol → protocol → two glitches). <b>🏙 Live Street:</b> nonstop deliveries with unexpected random incidents.</p>
<p class="small">After each incident you rate (1–5) how much you trust robots on this sidewalk. That's what we're studying.</p>
<div style="display:flex;gap:8px;flex-wrap:wrap;margin-top:10px"><button class="btn pri big" id="wStart">▶ Start Scenario 1 (no protocol)</button><button class="btn big" id="wLive">🏙 Try Live Street</button></div>`;
'''+s[b:]
R("updBtns();\n$('dlg').innerHTML=`<h3>Mission","updBtns();renderHUD();\n$('dlg').innerHTML=`<h3>Mission")
open(p,'w').write(s);print('ok')
