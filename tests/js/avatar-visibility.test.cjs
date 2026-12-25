const assert = require('node:assert/strict');
const fs = require('node:fs');
const css = fs.readFileSync('src/HireGameDev.Web/wwwroot/css/components.css', 'utf8');
const js = fs.readFileSync('src/HireGameDev.Web/wwwroot/js/site.js', 'utf8');
for (const selector of ['.c-avatar[hidden]', '.c-entity-mark[hidden]', '.c-btn[data-avatar-clear][hidden]']) {
  assert.ok(css.includes(selector), `Missing hidden rule for ${selector}`);
}
assert.match(css, /\.c-avatar\[hidden\],[\s\S]*?display:\s*none/);
assert.match(js, /previewImg\.hidden = false/);
assert.match(js, /fallbackEl\.hidden = true/);
assert.match(js, /headerImg\.hidden = true/);
assert.match(js, /headerFallback\.hidden = false/);
for (const view of ['Candidate/Onboarding', 'Candidate/Profile', 'Studio/EditProfile']) {
  const text = fs.readFileSync(`src/HireGameDev.Web/Views/${view}.cshtml`, 'utf8');
  assert.doesNotMatch(text, /<img\s+src=""/);
  assert.match(text, /data-avatar-preview/);
}
console.log('Avatar preview and hidden fallback checks passed.');
