/* Shared, testable watch state machine. No account credentials or network endpoint exist here. */
function initial() { return { packet: null, connected: false, receivedAt: 0, retiredSessions: [] }; }
function integer(n) { return typeof n === 'number' && isFinite(n) && Math.floor(n) === n; }
function percent(n) { return n === null || (typeof n === 'number' && isFinite(n) && n >= 0 && n <= 100); }
function epoch(n) { return n === null || (integer(n) && n > 0 && n <= 253402300799); }
function byteLength(raw) {
  var bytes = 0;
  for (var i = 0; i < raw.length && bytes <= 1024; i++) {
    var c = raw.charCodeAt(i);
    if (c < 128) bytes++;
    else if (c < 2048) bytes += 2;
    else if (c >= 55296 && c <= 56319 && i + 1 < raw.length && raw.charCodeAt(i + 1) >= 56320 && raw.charCodeAt(i + 1) <= 57343) { bytes += 4; i++; }
    else bytes += 3;
  }
  return bytes;
}
function parse(raw) {
  if (typeof raw !== 'string' || raw.length > 1024 || byteLength(raw) > 1024) throw new Error('size');
  var p = JSON.parse(raw);
  if (!p || p.v !== 1 || p.type !== 'quota.snapshot') throw new Error('version');
  if (typeof p.session !== 'string' || !/^[a-f0-9]{16}$/.test(p.session) || !integer(p.sequence) || p.sequence < 1 || p.sequence > 9007199254740991) throw new Error('sequence');
  if (!integer(p.sourceTime) || p.sourceTime < 0 || p.sourceTime > 253402300799 || !epoch(p.sentAt) || p.sentAt === null || p.sourceTime > p.sentAt + 300) throw new Error('time');
  if (!Array.isArray(p.remaining) || p.remaining.length !== 2 || !p.remaining.every(percent)) throw new Error('percent');
  if (!Array.isArray(p.resetAt) || p.resetAt.length !== 2 || !p.resetAt.every(epoch)) throw new Error('reset');
  if (!Array.isArray(p.offsetMinutes) || p.offsetMinutes.length !== 3 || !p.offsetMinutes.every(n => integer(n) && Math.abs(n) <= 840) || typeof p.stale !== 'boolean') throw new Error('flags');
  // Only the declared fields are retained, even if the sender accidentally includes extra data.
  var clean = { v: 1, type: 'quota.snapshot', session: p.session, sequence: p.sequence,
    sourceTime: p.sourceTime, sentAt: p.sentAt, remaining: p.remaining.slice(), resetAt: p.resetAt.slice(),
    offsetMinutes: p.offsetMinutes.slice(), stale: p.stale };
  if (p.details !== undefined) {
    var d = p.details;
    if (!Array.isArray(d) || d.length !== 7 || !(d[0] === null || (typeof d[0] === 'number' && isFinite(d[0]) && d[0] >= 0 && d[0] <= 1e12)) ||
        !epoch(d[1]) || !epoch(d[2]) || typeof d[3] !== 'boolean' || !epoch(d[4]) ||
        !integer(d[5]) || Math.abs(d[5]) > 840 || !integer(d[6]) || Math.abs(d[6]) > 840) throw new Error('details');
    clean.details = d.slice();
  }
  return clean;
}
function receive(state, raw, now) {
  var p = parse(raw), old = state.packet;
  if (p.sentAt > now + 300) throw new Error('future');
  if (state.retiredSessions.indexOf(p.session) !== -1) return { accepted: false, ack: null };
  if (old) {
    if (p.session === old.session && p.sequence < old.sequence) return { accepted: false, ack: null };
    if (p.session !== old.session && p.sentAt <= old.sentAt) return { accepted: false, ack: null };
    if (p.session === old.session && p.sequence === old.sequence) {
      if (JSON.stringify(p) !== JSON.stringify(old)) throw new Error('conflicting-sequence');
      return { accepted: false, ack: { v: 1, type: 'quota.ack', session: old.session, sequence: old.sequence } };
    }
    if (p.session !== old.session) { state.retiredSessions.push(old.session); if (state.retiredSessions.length > 4) state.retiredSessions.shift(); }
  }
  state.packet = p; state.receivedAt = now;
  return { accepted: true, ack: { v: 1, type: 'quota.ack', session: p.session, sequence: p.sequence } };
}
function time(at, offset) {
  if (!at) return '未知';
  var d = new Date((at + offset * 60) * 1000);
  function two(n) { return n < 10 ? '0' + n : '' + n; }
  return two(d.getUTCMonth() + 1) + '/' + two(d.getUTCDate()) + ' ' + two(d.getUTCHours()) + ':' + two(d.getUTCMinutes());
}
// The path is a short 80-degree arc, a straight section, then another arc.
// Allocate progress by path length so the colored length represents the actual percentage.
function trackSegments(value, width) {
  var arc = 68 * Math.PI * 80 / 180, straight = Math.max(0, width);
  var amount = value === null || !isFinite(value) ? 0 : Math.max(0, Math.min(100, value)) / 100 * (2 * arc + straight);
  return { left: Math.max(0, Math.min(100, amount / arc * 100)),
    line: Math.max(0, Math.min(straight, amount - arc)),
    right: Math.max(0, Math.min(100, (amount - arc - straight) / arc * 100)) };
}
function view(state, now) {
  var p = state.packet;
  if (!p) return { five: '—', week: '—', fiveReset: '等待手机', weekReset: '等待手机', fiveBar: 0, weekBar: 0,
    status: state.connected ? '等待额度数据' : '手机未连接', updated: '尚未同步', stale: true, buddy: 'WB —', buddyExpiry: '', card: 'Card —' };
  var stale = p.stale || !p.sourceTime || now - p.sourceTime > 180 || p.sourceTime > now + 300;
  function pct(n) { return n === null ? '—' : Math.round(n * 10) / 10 + '%'; }
  function reset(at, offset) { return at === null ? '重置未知' : at <= now ? '等待重置确认' : time(at, offset); }
  var details = p.details, buddyOld = !details || details[3] || !details[2] || now - details[2] > 900 || details[2] > now + 300;
  var buddy = !details || details[0] === null ? 'WB —' : 'WB ' + Math.round(details[0] * 100) / 100;
  var buddyExpiry = details && details[1] ? 'exp ' + time(details[1], details[5]).slice(0,5) : '';
  var card = details && details[4] ? 'Card ' + time(details[4], details[6]).slice(0,5) : 'Card —';
  if (buddyOld && details && details[0] !== null) buddy += ' *';
  if (stale && details && details[4]) card += ' *';
  return { five: pct(p.remaining[0]), week: pct(p.remaining[1]), buddy: buddy, buddyExpiry: buddyExpiry, card: card,
    fiveReset: reset(p.resetAt[0], p.offsetMinutes[1]), weekReset: reset(p.resetAt[1], p.offsetMinutes[2]),
    fiveBar: p.remaining[0] === null ? 0 : Math.round(p.remaining[0] * 1.4),
    weekBar: p.remaining[1] === null ? 0 : Math.round(p.remaining[1] * 1.4),
    status: !state.connected ? (stale ? '手机断开 · 旧数据' : '手机已断开') : stale ? '数据已过期' : '同步正常',
    updated: p.sourceTime ? time(p.sourceTime, p.offsetMinutes[0]) + ' 更新' : '尚未取得额度', stale: stale };
}
module.exports = { initial: initial, parse: parse, receive: receive, view: view, trackSegments: trackSegments };
