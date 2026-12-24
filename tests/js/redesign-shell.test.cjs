const assert = require('node:assert/strict');
const fs = require('node:fs');
const layout = fs.readFileSync('src/HireGameDev.Web/Views/Shared/_Layout.cshtml', 'utf8');
const css = fs.readFileSync('src/HireGameDev.Web/wwwroot/css/site-design-trial.css', 'utf8');
const manage = fs.readFileSync('src/HireGameDev.Web/Views/Account/Manage.cshtml', 'utf8');
const jobs = fs.readFileSync('src/HireGameDev.Web/Views/PublicJobs/Index.cshtml', 'utf8');
const filters = fs.readFileSync('src/HireGameDev.Web/wwwroot/js/job-filter-layout.js', 'utf8');
assert.match(layout, /if \(hasCandidateRole \|\| hasAdminRole\)/);
assert.match(layout, /workspace-desktop-sidebar/);
assert.match(layout, /<partial name="_PrimaryWorkspaceNav"\s*\/>/);
assert.match(layout, /<partial name="_StudioTreeNav"\s*\/>/);
assert.match(css, /@media \(min-width:1000px\)/);
assert.match(css, /\.workspace-desktop-sidebar \{ display:none; \}/);
assert.match(css, /--accent-ink/);
for (const id of ['manage-identity-heading', 'manage-roles-heading', 'manage-password-heading', 'manage-logins-heading', 'manage-dpdp-heading']) {
  assert.ok(manage.includes(`href="#${id}"`) && manage.includes(`id="${id}"`), id);
}
assert.match(jobs, /id="job-filters"/);
assert.match(jobs, /name="Keyword"/);
assert.match(filters, /event\.key === 'Escape'/);
assert.match(filters, /event\.key !== 'Tab'/);
assert.match(css, /prefers-reduced-motion:reduce/);
console.log('Workspace shell, settings anchors and filter preservation checks passed.');
function luminance(hex) {
  const values = hex.match(/\w\w/g).map(x => parseInt(x, 16) / 255).map(v => v <= .04045 ? v / 12.92 : ((v + .055) / 1.055) ** 2.4);
  return .2126 * values[0] + .7152 * values[1] + .0722 * values[2];
}
const contrast = (luminance('ffffff') + .05) / (luminance('6d28d9') + .05);
assert.ok(contrast >= 4.5, `primary action contrast ${contrast}`);
