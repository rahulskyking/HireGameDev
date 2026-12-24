# HireGameDev Operations & Multi-Domain Deployment Runbook (`M0.7` / `ADR-012`)

## 1. Three-Domain Topology
All three portals run cleanly from a single ASP.NET Core 8 deployment (`Portals:DeploymentMode = "All"`) behind Nginx, and can later be split into dedicated deployments by setting `Portals:DeploymentMode` to `Landing`, `Jobs`, or `Studio` per instance with zero controller rewrites:

| Host | Portal Role | Key Routes |
|---|---|---|
| `hiregamedev.com` | Brand Landing, Legal & Admin | `/`, `/Legal/Terms`, `/Legal/Privacy`, `/Legal/Grievance`, `/Admin` |
| `www.hiregamedev.com` | Canonical redirect | `301` -> `https://hiregamedev.com$request_uri` |
| `jobs.hiregamedev.com` | Candidate & Public Job Board | `/`, `/jobs/{slug}`, `/studios/{slug}`, Candidate Auth (`Google` + `GitHub` + Email) |
| `studio.hiregamedev.com` | Studio Hiring & Verification | `/`, Studio Auth (`Google` + Email; GitHub disabled), Studio onboarding/ATS |

### Local Multi-Subdomain Testing
`*.lvh.me` resolves to `127.0.0.1` out of the box without editing `/etc/hosts` (or use `jobs.localhost` / `studio.localhost` on modern browsers):
- Landing: `https://lvh.me:7196` (or `http://lvh.me:5142`)
- Jobs: `https://jobs.lvh.me:7196`
- Studio: `https://studio.lvh.me:7196`

## 2. OAuth Callback URLs to Register
Register exact HTTPS callback URIs per subdomain in Google Cloud Console and GitHub OAuth Apps:
- **Google OAuth** (Candidates + Studios):
  - Production: `https://jobs.hiregamedev.com/signin-google`, `https://studio.hiregamedev.com/signin-google`
  - Local Dev: `https://localhost:7196/signin-google`, `https://jobs.lvh.me:7196/signin-google`, `https://studio.lvh.me:7196/signin-google`
- **GitHub OAuth** (Candidates only — `jobs.`):
  - Production: `https://jobs.hiregamedev.com/signin-github`
  - Local Dev: `https://jobs.lvh.me:7196/signin-github` (or `https://localhost:7196/signin-github` in single-host mode)

## 3. Initial VPS Setup (Ubuntu 24.04 LTS + PostgreSQL 16 + Nginx)
1. **DNS**: Point `A` / `AAAA` records for `@`, `www`, `jobs`, and `studio` to the VPS public IP.
2. **System user & directories**:
   ```bash
   sudo useradd --system --home-dir /opt/hiregamedev --shell /usr/sbin/nologin hiregamedev
   sudo mkdir -p /opt/hiregamedev/releases /var/lib/hiregamedev/keys /var/log/hiregamedev /etc/hiregamedev /var/www/letsencrypt
   sudo chown -R hiregamedev:hiregamedev /var/lib/hiregamedev/keys /var/log/hiregamedev
   sudo chmod 0700 /var/lib/hiregamedev/keys
   ```
3. **TLS Certificate (Let's Encrypt multi-SAN)**:
   ```bash
   sudo certbot certonly --webroot -w /var/www/letsencrypt \
     -d hiregamedev.com -d www.hiregamedev.com \
     -d jobs.hiregamedev.com -d studio.hiregamedev.com
   ```
4. **Nginx & systemd**:
   - Copy `deploy/nginx/hiregamedev.conf` to `/etc/nginx/sites-available/hiregamedev.conf`, symlink into `sites-enabled`, run `sudo nginx -t && sudo systemctl reload nginx`.
   - Copy `deploy/systemd/hiregamedev.env.example` to `/etc/hiregamedev/hiregamedev.env`, populate secrets (`chmod 0600`), install `deploy/systemd/hiregamedev-web.service` into `/etc/systemd/system/`, and run `sudo systemctl daemon-reload && sudo systemctl enable hiregamedev-web`.

## 4. Backups & Restore Drills
- **Daily Cron (`/etc/cron.d/hiregamedev-backup`)**:
  ```cron
  15 21 * * * root RCLONE_REMOTE="r2:hiregamedev-backups/postgres" /opt/hiregamedev/scripts/backup-db.sh >> /var/log/hiregamedev/backup.log 2>&1
  ```
  *(21:15 UTC = 02:45 IST off-peak)*
- **Restore Verification Drill** (run before public launch and at least monthly):
  ```bash
  sudo /opt/hiregamedev/scripts/restore-test.sh /var/backups/hiregamedev/hiregamedev-YYYYMMDDTHHMMSSZ.dump.gpg
  ```

## 5. Activating GitHub Actions CI (`ci.yml`)
GitHub restricts third-party GitHub Apps without `workflows` scope from pushing directly under `.github/workflows/`. Activate the workflow from your local checkout with one command:
```bash
mkdir -p .github/workflows && cp deploy/github-actions/ci.yml .github/workflows/ci.yml
git add .github/workflows/ci.yml && git commit -m "chore(ci): enable GitHub Actions build and efbundle workflow" && git push
```


## Local development with Brevo

The base configuration now selects Brevo; a Development override may still select `Dev`. To send real mail locally, create the git-ignored `src/HireGameDev.Web/appsettings.Development.local.json` (do not add secrets to source control):

```json
{
  "Email": {
    "Provider": "Brevo",
    "FromAddress": "your-verified-sender@example.com",
    "FromName": "HireGameDev",
    "BrevoApiKey": "YOUR_PRIVATE_BREVO_API_KEY"
  }
}
```

Use a Brevo API key, an activated transactional account and a verified sender; replace the placeholders locally. The optional local file is loaded **after** environment variables and user secrets, and therefore overrides them. It is per-environment: the file above applies only when `ASPNETCORE_ENVIRONMENT=Development`. Restart after changes; the sender is selected during startup. The startup log identifies the selected provider and warns about a missing Brevo key without printing secrets. Explicitly set `Email:Provider` to `Dev` to use local previews rather than real mail.

Trigger a request with a new email/password signup or resend for an unconfirmed account. Existing registration emails do not trigger a new signup. Password reset sends only for an active, confirmed account. API acceptance is not inbox delivery: inspect Brevo's transactional logs and spam folder. Check activation, sender verification, quota and the server's public outbound IP if an IP allowlist is enabled. A localhost link must be opened on the computer running the app. Do not paste API keys, addresses or verification links into support requests. The app and migrations still require a configured local database.

## Transactional email: starting with Brevo Free

1. Create a Brevo account and check the current free plan and terms at https://help.brevo.com/hc/en-us/articles/208589409-About-Brevo-s-pricing-plans. Request activation of transactional sending if needed. The daily quota is shared across emails, including marketing. Domain and hosting may have separate costs.
2. Verify the sender and authenticate a domain you control with Brevo, publishing the DNS records Brevo provides. Set `Email__FromAddress` to an address on that domain. Never use the SMTP login as the sender address.
3. In the protected environment file set `Email__Provider=Brevo` and `Email__BrevoApiKey` to a Brevo **API key** (not an SMTP key). Never commit or paste keys into tickets/chat. Restart after changing configuration. Production config defaults to Brevo; check deployed environment and any higher-priority local overrides.
4. Before allowing real signups, test candidate and studio confirmations and password resets in actual inboxes; follow each HTTPS link on the correct portal. Test resends, expiry, spam folder and an unavailable provider in staging. Dev mode only writes local previews and must not be used for real email.
5. Monitor Brevo usage, bounces, queued messages and application errors; set up operational alerts for failures and quota pressure. API acceptance is not inbox delivery. Brevo may queue transactional emails after the daily limit; a delayed verification or reset link can expire, so users may need to request a fresh one. The application itself does not queue or automatically retry. Failed account emails are logged and users can retry; recovery responses remain generic. Establish a support contact and outage plan. Never log API keys or email links.

To switch to Resend later, verify the sender domain with Resend, set `Email__Provider=Resend` and `Email__ResendApiKey` in the protected environment, restart, and repeat the delivery tests. The old nested `Email__Resend__ApiKey` name is not read by the application. Never set both provider values; only the selected provider sends messages.

This configuration does not establish production readiness; complete the other release and privacy checks in `docs/FREE_RELEASE_READINESS.md`.
