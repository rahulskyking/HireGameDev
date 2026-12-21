const assert = require('node:assert/strict');
const fs = require('node:fs');
const vm = require('node:vm');
process.env.TZ = 'America/New_York';
function time(value, type = 'datetime') {
  return { textContent: 'UTC fallback', getAttribute(name) { return name === 'datetime' ? value : type; } };
}
const times = [time('2026-03-08T06:30:00Z'), time('2026-03-08T07:30:00Z'), time('2026-03-08'), time('invalid'), time('2026-03-08T07:30:00Z', 'date')];
const context = { document: { querySelectorAll: () => times }, Intl, Date };
vm.runInNewContext(fs.readFileSync('src/HireGameDev.Web/wwwroot/js/local-time.js', 'utf8'), context);
assert.match(times[0].textContent, /1:30/);
assert.match(times[1].textContent, /3:30/);
assert.equal(times[2].textContent, 'UTC fallback');
assert.equal(times[3].textContent, 'UTC fallback');
assert.doesNotMatch(times[4].textContent, /3:30/);
console.log('Local-time checks passed (DST transition, date-only exclusion and UTC fallback).');
