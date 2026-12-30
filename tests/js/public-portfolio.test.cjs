const assert = require('node:assert/strict');
const fs = require('node:fs');
const read = path => fs.readFileSync(path, 'utf8');
const controller = read('src/HireGameDev.Web/Controllers/PublicPortfolioController.cs');
const service = read('src/HireGameDev.Infrastructure/Services/PublicPortfolioService.cs');
const settings = read('src/HireGameDev.Web/Views/PublicPortfolio/Settings.cshtml');
const page = read('src/HireGameDev.Web/Views/PublicPortfolio/Profile.cshtml');
assert.match(controller, /noindex, nofollow, noarchive/);
assert.match(controller, /private, no-store/);
assert.match(controller, /AuthorizationPolicies\.CandidateOnly/);
assert.match(service, /p\.PublicPortfolioPublished && p\.PublicPortfolioSlug == slug/);
assert.match(service, /PublicPortfolioFields\.Photo/);
assert.match(service, /t\.IsNda \? "Confidential project"/);
assert.match(settings, /new items you add later/);
assert.match(settings, /separate from studio discovery/);
assert.match(page, /noopener noreferrer nofollow/);
console.log('Public portfolio privacy and UI wiring checks passed.');
const styles = read('src/HireGameDev.Web/wwwroot/css/public-portfolio.css');
for (const section of ['resume-about', 'resume-experience', 'resume-games', 'resume-skills', 'resume-links']) {
  assert.ok(page.includes(`id="${section}"`), `Missing résumé section: ${section}`);
}
assert.match(page, /!hasMain \|\| !hasSide/); // Avoid a blank column when sections are hidden or empty.
assert.match(page, /if \(Model\.HasPhoto\)/);
assert.match(page, /if \(Model\.Experience\.Count > 0\)/);
assert.match(styles, /@media \(max-width: 700px\)/);
assert.match(styles, /@media print/);
console.log('Résumé layout and responsive checks passed.');
