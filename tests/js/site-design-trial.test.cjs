const assert = require('node:assert/strict');
const fs = require('node:fs');
const css = fs.readFileSync('src/HireGameDev.Web/wwwroot/css/site-design-trial.css', 'utf8');
const layout = fs.readFileSync('src/HireGameDev.Web/Views/Shared/_Layout.cshtml', 'utf8');
assert.match(layout, /site-design-trial\.css/);
assert.match(css, /\[data-theme='light'\]/);
assert.match(css, /\[data-theme='dark'\]/);
assert.match(css, /prefers-color-scheme:\s*dark/);
assert.match(css, /body\.home-landing/);
function luminance(hex) {
  const rgb = hex.match(/\w\w/g).map(x => parseInt(x, 16) / 255).map(v => v <= .04045 ? v / 12.92 : ((v + .055) / 1.055) ** 2.4);
  return .2126 * rgb[0] + .7152 * rgb[1] + .0722 * rgb[2];
}
function ratio(a, b) { const [x, y] = [luminance(a), luminance(b)].sort((x, y) => y - x); return (x + .05) / (y + .05); }
const blocks = [...css.matchAll(/(?:^|\n)(?::root,\s*\n\[data-theme='light'\]|:root\[data-theme='dark'\],\s*\n\[data-theme='dark'\])\s*\{([^}]*)\}/g)];
assert.equal(blocks.length, 2);
for (const [, block] of blocks) {
  const vars = Object.fromEntries([...block.matchAll(/--([\w-]+):\s*#([\da-f]{6})/gi)].map(([, name, hex]) => [name, hex]));
  for (const [fg, bg] of [['text','surface'], ['text-muted','bg'], ['text-muted','surface-2']]) {
    assert.ok(vars[fg] && vars[bg] && ratio(vars[fg], vars[bg]) >= 4.5, `${fg} on ${bg} should have readable contrast`);
  }
}
console.log('Site design trial token and contrast checks passed.');
