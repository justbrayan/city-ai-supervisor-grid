/* Shanghai Trust Protocol v6 — City Grid core (M1)
 * Pure logic: no DOM, no canvas, no globals except the exported factory.
 * Kept engine-agnostic so it can be ported to Unity C# later.
 *
 * Privacy boundary: the Grid only ever receives robot snapshots
 * (id, name, company, position, direction, speed, status). It never
 * receives or stores anything about people. Keeping clear of people is
 * done by each robot's own local sensors, under a rule the Grid sets.
 *
 * Locked protocol rules implemented here (handoff §4.1 / PROJECT_MEMORY):
 *  - Ex Ante registration + anti-hoarding: a sidewalk claim is valid only
 *    if the robot is already en route and the claim is ≤ 3 min ahead.
 *  - Corner capacity: at most 2 robots in a corner zone, one direction at
 *    a time. Requests are served first come, first served so neither
 *    direction is starved.
 */
(function (root) {
  'use strict';

  var RULES = { claimWindowMin: 3, cornerCap: 2, lookAhead: 70 };

  function createGrid(opts) {
    opts = opts || {};
    var now = opts.now || function () { return 0; };   // city clock, minutes
    var onEvent = opts.onEvent || null;

    var zones = [];          // corner zones {id,label,x0,x1,y0,y1,adm:Set,wait:Map}
    var reg = new Map();     // robot id -> record {id,name,co,x,y,dir,status,governed,cmd,why,zone}
    var events = [];         // timestamped decision log (feeds the v6 console in M4)
    var t = 0;               // seconds since reset (ordering only)
    var seq = 0;

    function emit(tag, text, id, extra) {
      var ev = { n: ++seq, t: now(), tag: tag, text: text, id: id || null, x: extra || null };
      events.push(ev);
      if (events.length > 300) events.shift();
      if (onEvent) onEvent(ev);
      return ev;
    }

    function reset(zoneDefs) {
      zones = (zoneDefs || []).map(function (z) {
        return { id: z.id, label: z.label || z.id, x0: z.x0, x1: z.x1, y0: z.y0, y1: z.y1, adm: new Set(), wait: new Map() };
      });
      reg.clear();
      events.length = 0;
      t = 0;
    }

    function rec(s) {
      var r = reg.get(s.id);
      if (!r) {
        r = { id: s.id, name: s.name, co: s.co, cmd: 'go', why: '', zone: null, claimed: false };
        reg.set(s.id, r);
      }
      return r;
    }

    /* Ex Ante claim. leadMin = how far ahead the claim is; enRoute = robot already moving. */
    function claim(s, leadMin, enRoute) {
      var r = rec(s);
      var ok = leadMin <= RULES.claimWindowMin && !!enRoute;
      if (ok) {
        r.claimed = true;
        emit('ROUTE REG', r.name + ' registered its route. Slot approved.', r.id);
      } else {
        emit('ANTI-HOARDING', r.name + ' tried to lock the sidewalk ' + leadMin + ' min ahead. Blocked: claims must be ≤ ' +
          RULES.claimWindowMin + ' min ahead and en route.', r.id);
      }
      return ok;
    }

    function inZone(z, x, y) { return x >= z.x0 && x <= z.x1 && y >= z.y0 && y <= z.y1; }

    function occupancy(z) {
      var ids = new Set(z.adm), dirs = new Set();
      reg.forEach(function (r) { if (r.seen && inZone(z, r.x, r.y)) ids.add(r.id); });
      ids.forEach(function (id) { var r = reg.get(id); if (r && r.dir) dirs.add(r.dir); });
      return { n: ids.size, dirs: dirs };
    }

    function fits(z, r) {
      var o = occupancy(z);
      if (o.n >= RULES.cornerCap) return false;
      if (!r.dir || o.dirs.size === 0) return true;
      return o.dirs.size === 1 && o.dirs.has(r.dir);
    }

    function setCmd(r, cmd, why, zone) {
      if (r.cmd === cmd && r.why === why) return;
      r.cmd = cmd; r.why = why; r.zone = zone || null;
      if (cmd === 'hold') emit('CAPACITY', 'Corner ' + zone.label + ' full or busy the other way. ' + r.name + ' holding outside.', r.id);
      else if (why === 'admitted') emit('SLOT', r.name + ' cleared to pass corner ' + zone.label + '.', r.id);
    }

    /* snapshot: [{id,name,co,x,y,dir(-1|0|1),speed,status,governed}] — robots only. */
    function tick(dt, snapshot) {
      t += dt;
      var seen = new Set();
      snapshot.forEach(function (s) {
        seen.add(s.id);
        var r = rec(s);
        if (!r.claimed) claim(s, 0, true);       // every robot registers on first sight
        r.x = s.x; r.y = s.y; r.dir = s.dir; r.speed = s.speed; r.status = s.status;
        r.governed = !!s.governed; r.seen = true;
      });
      reg.forEach(function (r, id) {
        if (!seen.has(id)) {
          reg.delete(id);
          zones.forEach(function (z) { z.adm.delete(id); z.wait.delete(id); });
        }
      });

      zones.forEach(function (z) {
        // release admissions once the robot has left the zone and is moving away
        z.adm.forEach(function (id) {
          var r = reg.get(id);
          if (!r || (!inZone(z, r.x, r.y) && !inZone(z, r.x + r.dir * RULES.lookAhead, r.y))) z.adm.delete(id);
        });
        // governed robots about to enter request a slot
        reg.forEach(function (r) {
          if (!r.governed || z.adm.has(r.id)) return;
          var inside = inZone(z, r.x, r.y), next = inZone(z, r.x + r.dir * RULES.lookAhead, r.y);
          if (inside) { z.adm.add(r.id); z.wait.delete(r.id); return; }   // already in (e.g. spawned inside)
          if (next && !z.wait.has(r.id)) z.wait.set(r.id, t);
          if (!next) z.wait.delete(r.id);
        });
        // first come, first served: stop at the first request that doesn't fit
        var q = Array.from(z.wait.entries()).sort(function (a, b) { return a[1] - b[1]; });
        for (var i = 0; i < q.length; i++) {
          var r = reg.get(q[i][0]);
          if (!r || !fits(z, r)) break;
          z.adm.add(r.id); z.wait.delete(r.id);
        }
      });

      reg.forEach(function (r) {
        if (!r.governed) return;
        var held = null;
        zones.forEach(function (z) { if (!held && z.wait.has(r.id)) held = z; });
        if (held) setCmd(r, 'hold', 'capacity', held);
        else {
          var adm = null;
          zones.forEach(function (z) { if (!adm && z.adm.has(r.id)) adm = z; });
          setCmd(r, 'go', adm ? 'admitted' : '', adm);
        }
      });
    }

    function instruction(id) {
      var r = reg.get(id);
      return r ? { cmd: r.cmd, why: r.why, zone: r.zone && r.zone.label } : { cmd: 'go', why: '', zone: null };
    }

    return {
      RULES: RULES,
      reset: reset,
      emit: emit,
      claim: claim,
      tick: tick,
      instruction: instruction,
      events: function () { return events; },
      registered: function () { return Array.from(reg.values()); },
      zones: function () { return zones; }
    };
  }

  root.createGrid = createGrid;
})(typeof globalThis !== 'undefined' ? globalThis : this);
