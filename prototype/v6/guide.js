/* Shanghai Trust Protocol v6 — Protocol Guide (a drawer; the simulation keeps running).
 * Every card describes what the CODE does today. `code` lists the functions/strings that implement it
 * (checked by tests/run6.js), and status says implemented / partial / planned.
 */
var GUIDE = [
  { id: 'reg', icon: '📝', name: 'Route registration (before the trip)', status: 'impl', code: ['ROUTE REG', 'routeLabel'],
    problem: 'Robots from different companies can\'t see each other\'s plans, so nobody knows two robots are about to meet.',
    how: 'When the protocol is ON, every robot tells the City Grid its route, destination, expected time and speed as it sets off (or the moment the protocol is switched on).',
    grid: 'Keeps one shared list of every robot\'s plan and live position. Companies still steer their own robots.',
    before: 'Each company sees only its own robots.', after: 'The Grid sees every planned route (lines in the Protocol Grid view).',
    example: 'Console: "Meituan M-01 registered a delivery route to a building on Wujiang Rd (through the narrow lane, …)".', demo: 'reg', svg: 'reg' },
  { id: 'slot', icon: '⏱', name: 'Anti-hoarding time slots', status: 'impl', code: ['claimWindow', 'booking time not used'],
    problem: 'A company could reserve sidewalks far ahead and block everyone else.',
    how: 'A robot only gets a slot for a 1-robot stretch when it is about to arrive (within 9 s ≈ 3 city minutes). Who registered first never decides priority.',
    grid: 'Grants slots just in time; ignores booking time when choosing who goes first.',
    before: 'First to book could hog the passage.', after: 'Slots go to robots that are actually there, by the yield rules below.',
    example: 'Decision line: "…waiting ≈8 s costs less than a detour; booking time not used".', demo: 'slot', svg: 'slot' },
  { id: 'yield', icon: '⚖️', name: 'Conflict prediction + yield (1-robot passages and narrow sidewalks)', status: 'impl', code: ['coordinateUnit', 'PREDICT', 'holdFor'],
    problem: 'Two robots meet head-on where only one fits: both stop, inch forward, freeze, repeat (stop-advance-freeze).',
    how: 'The Grid compares registered routes and predicts the meeting about 20 s ahead. The robot that can give way most cheaply waits in a pull-over pocket (or doorway recess) or takes a detour; the other goes first. Then they swap.',
    grid: 'Sends "wait in the pocket" or "reroute" to one robot, "go" to the other; checks each robot confirmed and followed it.',
    before: 'Head-on freeze in one of the 70 real narrow lanes (弄) around West Nanjing Rd.', after: 'One robot waits, one passes; the console logs "Conflict prevented".',
    example: 'Protocol Testing → Conflict Prediction; or Free Roam → ⚙ Sandbox Settings → ⚡ "Robots converge on a narrow lane".', demo: 'yield', svg: 'yield' },
  { id: 'share', icon: '🔀', name: 'Shared observations + dynamic rerouting', status: 'impl', code: ['observe', 'rerouteCheck', 'improveAbs', 'cooldown'],
    problem: 'One robot sees a crowd or a van blocking the sidewalk, but robots from other companies drive into it anyway.',
    how: 'Robots report anonymous crowd counts and obstacles on their segment. The Grid marks it busy / congested / blocked and reroutes robots heading there, only when the new route is clearly better (≥6 s and ≥15 %) and not more often than every 12 s. When it clears, robots may go back.',
    grid: 'Keeps a live map of segment status from every company\'s sensors; narrow sidewalks count as congested sooner.',
    before: 'Each company finds the problem only when its robot arrives.', after: 'A Meituan robot\'s report reroutes an Ele.me robot before it gets there.',
    example: 'Console: "Meituan M-06\'s sensors detected an obstacle… Segment marked blocked and shared with all fleets", then "AI identified a better route for Ele.me E-03".', demo: 'share', svg: 'share' },
  { id: 'people', icon: '🧍', name: 'People first', status: 'part', code: ['YIELDING: PEOPLE ON CROSSING', 'BACKING OFF: MAKING ROOM', 'landingAt'],
    problem: 'Robots block ramps and crossings or push through crowds.',
    how: 'Robots always keep their own sensors: they back off from people, wait for the green behind the curb ramp (never on it), and yield on a zebra while someone is in their path. Robot bodies stay off bike lanes. Pedestrians are never scored or queued.',
    grid: 'Never asks a robot to override its own safety stop; people are not part of any priority calculation.',
    before: 'Robots wait on ramps and nose into people.', after: 'Ramps and crossings stay clear.',
    example: 'A robot at a zebra shows "YIELDING: PEOPLE ON CROSSING". Partial: the 3 m keep-clear circle around a busy ramp is in the code (grid.js) but not used in the live city.', svg: 'people' },
  { id: 'lost', icon: '📡', name: 'Lost-contact handling + escalation', status: 'impl', code: ['DISCONNECT', 'autoEscalate', 'DISPATCH'],
    problem: 'A robot that goes offline freezes where it is (maybe on a ramp) and nobody can command it.',
    how: 'If a robot is silent for 1.5 s the Grid keeps its last position, marks the sidewalk it occupies as blocked, and warns robots heading there. An offline robot can\'t be steered remotely, so escalation sends a street marshal in person (automatically after 30 s).',
    grid: 'Reroutes others away from the silent robot; records which company is responsible.',
    before: 'Others drive into the frozen robot; a wheelchair user waits.', after: 'Traffic flows around it until a person moves it.',
    example: 'Protocol Testing → Lost-Contact Handling; or Free Roam → ⚙ Sandbox Settings → ⚡ "Robot loses connection".', demo: 'lost', svg: 'lost' },
  { id: 'comply', icon: '👮', name: 'Compliance monitoring', status: 'impl', code: ['violation', 'VIOLATION'],
    problem: 'A robot\'s firmware says "OK" to an instruction but keeps doing what it wanted.',
    how: 'The Grid compares each robot\'s position with what it was told. If it entered a passage it was told to wait for, or kept its old route after confirming a reroute, the Grid flags it and tells nearby robots to hold. An inspector report or escalation brings the company\'s operator in.',
    grid: 'Protects everyone else first, then logs the violation against the company.',
    before: 'A rogue robot causes the jam the protocol was meant to prevent.', after: 'The rogue robot is isolated and flagged within seconds.',
    example: 'Protocol Testing → Compliance Monitoring; or Free Roam → ⚙ Sandbox Settings → ⚡ "Robot ignores Grid instructions".', demo: 'comply', svg: 'comply' },
  { id: 'fair', icon: '🤝', name: 'Fairness between companies', status: 'impl', code: ['ledger', 'fairness'],
    problem: 'The same company could always be the one told to wait.',
    how: 'A ledger counts how often each company has yielded; a company that already yielded more is less likely to yield again. A robot waiting more than 20 s gets priority over new arrivals; after 30 s the Grid looks for a detour instead.',
    grid: 'Balances who waits; no robot waits forever.',
    before: 'Possible starvation of one direction or one company.', after: 'Waiting is shared; long waits end.',
    example: 'Decision line: "fairness: Ele.me E-02 has waited 21 s for the narrow lane".', demo: 'yield', svg: 'fair' },
  { id: 'privacy', icon: '🔒', name: 'Privacy boundary', status: 'impl', code: ['aggregate count, no identities'],
    problem: 'People don\'t want robots or the city tracking them.',
    how: 'The Grid only receives robot data plus anonymous counts of people near each robot. The Protocol Grid view never shows individual people.',
    grid: 'Coordinates robots without knowing who anyone is.',
    before: 'Unclear what each company\'s cameras keep.', after: 'Only counts reach the city.',
    example: 'Switch to 🛰 Protocol Grid: robots and routes, no people.', demo: 'privacy', svg: 'privacy' },
  { id: 'corner', icon: '🚧', name: 'Corner capacity (max 2 robots, one direction)', status: 'part', code: ['cornerCap'],
    problem: 'Many rerouting apps pick the same corner and jam it.',
    how: 'At most two robots per tight corner, all moving the same way.',
    grid: 'The rule is in the code (grid.js) but not used in the live city; the live coordinator handles 1-robot passages and narrow sidewalks instead.',
    before: 'Five robots wedge into one corner.', after: 'Two at a time, one direction.', example: 'Not shown in the live city (the old v5 demo was removed).', svg: 'corner' },
  { id: 'fine', icon: '🧾', name: 'Rule-breach enforcement (forced stop, fine, suspension)', status: 'part', code: ['FORCED STOP: RULE BREACH'],
    problem: 'Rules mean little without consequences.',
    how: 'A robot entering a keep-clear zone is force-stopped, its company fined and the robot slowed. The rule is in the code (grid.js) but not used in the live city; the live coordinator flags violations but does not fine.',
    grid: 'Not active in the live city.', before: '—', after: '—', example: 'Not shown in the live city (the old v5 demo was removed).', svg: 'fine' },
  { id: 'crowdaware', icon: '👥', name: 'Crowd-Aware Sidewalk Management', status: 'impl', code: ['crowdWait', 'routeHold', 'orderTry', 'ptCrowd'],
    problem: 'Busy commercial sidewalks fill with people standing and walking slowly. Robots that push through make the sidewalk unsafe and slow everyone down.',
    how: 'Robots slow down near people (normal crowds) and yield when someone is in their path. They report anonymous counts; when a segment is too crowded the Grid marks it highly congested, reroutes approaching robots or tells them to wait at a safe spot before it, and releases them only on a fresh report that it cleared. Restaurants hold new orders whose every route needs that segment and dispatch them once a safe route exists (other routes and restaurants keep working). A segment nobody has re-observed is not assumed clear.',
    grid: 'Sees counts per segment with timestamps, never people. Protocol OFF: robots drive in at full speed and restaurants dispatch regardless.',
    before: 'Robots squeeze through standing crowds; restaurants keep sending more.', after: 'Robots slow down, wait or detour; orders wait until the sidewalk clears.',
    example: '🧪 Protocol Testing → Crowd-Aware Sidewalk Management, or the Sandbox Settings event "Pedestrian surge".', svg: 'people' },
  { id: 'operator', icon: '🛰', name: 'Human operator oversight (limited visibility)', status: 'impl', code: ['gkBeat', 'gkSense', 'gkSeg', 'opTake', 'opDispatch', 'opVerify'],
    problem: 'Someone has to supervise the automated Grid, but the Grid only knows what robots report: it can be incomplete, outdated or contradictory.',
    how: 'Operator Mode shows only robot reports with timestamps: recent, outdated, unknown, confirmed by several robots, or conflicting. The operator can request observations, drive a stuck but responsive robot by hand (safety stops stay on), dispatch recovery personnel to robots that are overturned, broken or offline, and verify an incident only after a robot reports the area clear. After an overturn the crew checks the food (50/50): good food continues, damaged food triggers a replacement order with a new robot.',
    grid: 'Robot telemetry and sensor reports only; disconnected robots keep their last known position; people are never shown.',
    before: 'An all-seeing dashboard that pretends to know the street.', after: 'An operator who knows what is reported, what is old, what is unknown, and asks for more before acting.',
    example: '🛰 Operator tab: click a robot, request observations, take manual control of a stuck robot, dispatch recovery personnel.', svg: 'lost' },
  { id: 'stranded', icon: '🛑', name: 'Stranded robot response', status: 'impl', code: ['strandCause', 'legitStop', 'blockAndNotify', 'companyStep', 'sendCrew'],
    problem: 'A robot stops for good (motor fault, navigation fault, lost connection) on a sidewalk, crossing or narrow passage and blocks everyone.',
    how: 'After 12 s the Grid checks movement history, status and surroundings so normal waiting (pockets, red lights, yielding) never counts. Then it marks the segment blocked, notifies the company and the inspector together, warns approaching robots, waits for the company\'s remote diagnosis and sends a recovery crew if that fails. The inspector verifies the area.',
    grid: 'Knows the robot stopped and where; sees stage, company acknowledgement and recovery. Protocol OFF: only the robot\'s own company may notice (late, via its own telemetry).',
    before: 'Robots pile up behind a dead robot; nobody tells its company or the city.', after: 'Segment closed within seconds, others rerouted, company and inspector on it.',
    example: '🧪 Protocol Testing → Stranded Robot Response, or the Sandbox Settings event "Robot breaks down".', svg: 'lost' },
  { id: 'angry', icon: '😠', name: 'Physical interference response', status: 'impl', code: ['knockOver', 'interferenceStep', 'incEvidence', 'INC_STAGES'],
    problem: 'Someone kicks a robot over or shoves it toward the road.',
    how: 'The robot reports impact, tilt, displacement and lost traction. Nearby connected robots corroborate with their own cameras / lidar; the Grid raises its confidence and only then confirms. It is recorded as SUSPECTED physical interference: nobody is accused or identified. The spot is marked obstructed, company and inspector are notified together, robots are kept away and a recovery crew rights or removes the robot.',
    grid: 'Robot sensor readings and other robots\' observations only. People never appear in the Grid. Statuses: Suspected → Confirmed → Company / Inspector notified → Recovery requested → In progress → Resolved → Verified.',
    before: 'The robot lies on the sidewalk; only its own company gets an alarm, late.', after: 'Corroborated within seconds, area closed, recovery dispatched, inspector verifies.',
    example: '🧪 Protocol Testing → Physical Interference Response, or the Sandbox Settings event "Robot knocked over".', svg: 'comply' },
  { id: 'weights', icon: '⚙️', name: 'City-set priority weights', status: 'plan', code: [],
    problem: 'Who decides how much hot food or a fairness debt counts?', how: 'Planned: weights published and set by the city. Today they are fixed assumptions in the code (team to confirm).', grid: 'Not built yet.', before: '—', after: '—', example: '—', svg: 'plan' }
];
var GSTAT = { impl: ['Implemented', 'impl'], part: ['Partial', 'part'], plan: ['Planned', 'plan'] };

function guideSvg(k) {
  var R = function (x, y, c, t) { return '<rect x="' + (x - 11) + '" y="' + (y - 8) + '" width="22" height="16" rx="4" fill="' + c + '"/><text x="' + x + '" y="' + (y + 4) + '" font-size="10" font-weight="900" text-anchor="middle" fill="#fff">' + (t || '') + '</text>'; };
  var walk = '<rect x="0" y="34" width="320" height="34" fill="#ebe2cf"/>', stalls = '<rect x="110" y="10" width="100" height="26" fill="#d6c7a8"/><text x="160" y="27" font-size="9" text-anchor="middle">stalls</text>';
  var arrow = function (x1, y1, x2, y2, c) { return '<line x1="' + x1 + '" y1="' + y1 + '" x2="' + x2 + '" y2="' + y2 + '" stroke="' + c + '" stroke-width="3" marker-end="url(#ah)"/>'; };
  var defs = '<defs><marker id="ah" markerWidth="8" markerHeight="8" refX="6" refY="4" orient="auto"><path d="M0,0 L8,4 L0,8 z" fill="#334155"/></marker></defs>';
  var body = {
    reg: walk + R(40, 51, '#d99a00', 'M') + R(280, 51, '#1677ff', 'E') + '<path d="M52 51 H268" stroke="#d99a00" stroke-dasharray="5 4" stroke-width="2"/><text x="160" y="88" font-size="11" text-anchor="middle">both routes are known to the Grid</text>',
    slot: walk + stalls + R(70, 51, '#d99a00', 'M') + '<text x="160" y="88" font-size="11" text-anchor="middle">slot granted only when you are ~9 s away</text>',
    yield: walk + stalls + R(150, 51, '#d99a00', 'M') + arrow(162, 51, 200, 51, '#d99a00') + '<rect x="222" y="6" width="34" height="26" fill="none" stroke="#0d9488" stroke-dasharray="4 3"/>' + R(239, 19, '#1677ff', 'E') + '<text x="160" y="88" font-size="11" text-anchor="middle">E waits in the pocket · M passes · then E goes</text>',
    share: walk + R(60, 51, '#d99a00', 'M') + '<rect x="150" y="38" width="30" height="26" fill="#f97316"/><text x="165" y="32" font-size="9" text-anchor="middle">van</text>' + R(280, 51, '#1677ff', 'E') + '<path d="M280 60 Q 200 100 120 70" fill="none" stroke="#1677ff" stroke-width="2" marker-end="url(#ah)"/><text x="160" y="94" font-size="11" text-anchor="middle">M reports the van → E rerouted early</text>',
    people: walk + '<rect x="140" y="68" width="40" height="30" fill="#f3f4f6"/><circle cx="160" cy="80" r="7" fill="#7c3aed"/>' + R(160, 44, '#d99a00', 'M') + '<text x="250" y="88" font-size="11" text-anchor="middle">robot waits; person crosses</text>',
    lost: walk + R(160, 51, '#bdc1c6', '?') + '<circle cx="160" cy="51" r="18" fill="none" stroke="#5f6368" stroke-dasharray="4 3"/>' + R(60, 51, '#1677ff', 'E') + '<path d="M70 60 Q 120 100 200 70" fill="none" stroke="#1677ff" stroke-width="2" marker-end="url(#ah)"/><text x="160" y="96" font-size="11" text-anchor="middle">silent robot = blocked; others go around; marshal sent</text>',
    comply: walk + stalls + R(140, 51, '#1677ff', 'E') + '<circle cx="140" cy="51" r="16" fill="none" stroke="#d93025" stroke-width="3"/>' + R(250, 51, '#d99a00', 'M') + '<text x="160" y="88" font-size="11" text-anchor="middle">told to wait, kept going → flagged; others hold</text>',
    fair: '<text x="160" y="40" font-size="13" text-anchor="middle">yields so far · Meituan 3 · Ele.me 1</text><text x="160" y="66" font-size="11" text-anchor="middle">→ Ele.me waits next time; nobody waits > 30 s</text>',
    privacy: '<rect x="0" y="0" width="320" height="100" fill="#f8f9fa"/>' + R(80, 50, '#d99a00', 'M') + R(240, 50, '#1677ff', 'E') + '<text x="160" y="90" font-size="11" text-anchor="middle">Grid view: robots + "7 people (count)" · no faces, no tracks</text>',
    corner: '<rect x="0" y="0" width="320" height="100" fill="#ebe2cf"/>' + R(120, 40, '#d99a00', 'A') + R(150, 40, '#d99a00', 'A') + R(250, 40, '#16a34a', 'C') + '<text x="160" y="88" font-size="11" text-anchor="middle">two at a time, one direction (scripted demo)</text>',
    fine: '<rect x="0" y="0" width="320" height="100" fill="#ebe2cf"/><circle cx="160" cy="50" r="34" fill="rgba(16,185,129,.2)" stroke="#059669" stroke-dasharray="6 4"/>' + R(220, 50, '#ea7a12', 'B') + '<text x="160" y="96" font-size="11" text-anchor="middle">entered the zone → forced stop + fine (scripted demo)</text>',
    plan: '<rect x="0" y="0" width="320" height="100" fill="#f1f5f9"/><text x="160" y="56" font-size="13" text-anchor="middle" fill="#64748b">planned — not in the simulation yet</text>'
  }[k] || '';
  return '<svg viewBox="0 0 320 100" role="img" aria-label="diagram">' + defs + body + '</svg>';
}
function renderGuide() {
  var el = $('guide'); if (!el) return;
  var sb = mode === 'live';
  el.innerHTML = '<div style="display:flex;justify-content:space-between;align-items:center;gap:8px"><h2 style="margin:0;font-size:15px">📘 Protocol Guide · how the City Grid protocols work</h2><button class="btn" id="gClose">✕ Close</button></div>' +
    '<p class="small">The simulation keeps running while this is open. <b>Protocol OFF</b> is the baseline: each company\'s robot plans alone with its own sensors; nothing reaches the city. <b>Protocol ON</b> switches on the rules below for every robot on the map. ' +
    '<span class="gst impl">Implemented</span> works in the live simulation · <span class="gst part">Partial</span> limited or scripted demo only · <span class="gst plan">Planned</span> not built.</p>' +
    GUIDE.map(function (p) {
      return '<div class="gcard"><h3><span class="ic">' + p.icon + '</span>' + p.name + ' <span class="gst ' + GSTAT[p.status][1] + '">' + GSTAT[p.status][0] + '</span></h3>' +
        guideSvg(p.svg) +
        '<dl><dt>Problem</dt><dd>' + p.problem + '</dd><dt>How it works</dt><dd>' + p.how + '</dd><dt>What the City Grid / robots do differently</dt><dd>' + p.grid + '</dd></dl>' +
        '<div class="gcols"><div class="gbef"><b>Before (protocol OFF)</b><br>' + p.before + '</div><div class="gaft"><b>After (protocol ON)</b><br>' + p.after + '</div></div>' +
        '<div class="small" style="margin-top:6px"><b>In the simulation:</b> ' + p.example + '</div>' +
        (p.demo ? '<button class="btn" style="margin-top:8px" data-gdemo="' + p.demo + '" ' + (sb ? '' : 'disabled title="Available in Free Roam"') + '>▶ Show me on the map</button>' + (sb ? '' : ' <span class="small">(open 🚶 Free Roam to use demos)</span>') : '') + '</div>';
    }).join('');
  $('gClose').onclick = closeGuide;
  el.onclick = function (e) { var b = e.target.closest('button'); if (b && b.dataset.gdemo) { guideDemo(b.dataset.gdemo); } };
}
function openGuide() { renderGuide(); $('guide').classList.add('show'); }
function closeGuide() { $('guide').classList.remove('show'); cv.focus({preventScroll:true}); }
/* demos run inside the current sandbox: nothing is reset */
function guideDemo(k) {
  if (mode !== 'live' || !LW) return;
  var toGrid = function () { if (view !== 'grid') { switchView('grid'); document.querySelectorAll('#viewSeg button').forEach(function (b) { b.classList.toggle('on', b.dataset.v === 'grid'); }); } };
  var look = function (x, y) { camFree(); cam.tx = x; cam.ty = y; cam.base = Math.max(cam.base, .7); };
  if (['reg', 'slot', 'yield', 'share', 'lost', 'comply', 'privacy'].indexOf(k) >= 0 && !protocolOn()) { setProtocol(true); renderProtoBtn(); toast('Protocol switched ON for this demo.'); }
  if (k === 'reg' || k === 'privacy') { toGrid(); var r = robots.filter(function (q) { return q.fleet && q.status !== 'done'; })[0]; if (r) { selectRobot(r); look(r.x, r.y); } }
  else if (k === 'yield' || k === 'slot') { fireEvent('converge', false); toGrid(); look(1200, g.y0 - 100); }
  else if (k === 'share') { fireEvent('obstacle', false); fireEvent('converge', false); toGrid(); look(1200, g.y0 - 100); }
  else if (k === 'lost') { var ev = fireEvent('disconnect', false); toGrid(); if (ev && ev.res.robot) look(ev.res.robot.x, ev.res.robot.y); }
  else if (k === 'comply') { fireEvent('rogue', false); fireEvent('obstacle', false); fireEvent('converge', false); toGrid(); look(1200, g.y0 - 100); }
  closeGuide();
}
