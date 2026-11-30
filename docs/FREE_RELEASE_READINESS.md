# Free release: enabled flows and remaining gates

**Code availability is not production readiness.** The owner requested the built flow be enabled across environments. This change exposes personal-data workflows; do not deploy or accept real data until the outstanding checks below are resolved.

## Enabled in code for production

- Candidate application review, submission, tracking and withdrawal; Studio applicant review and status changes; Candidate and Studio recommendations and discovery.
- Plan settings, search quotas and manual Studio tier assignment, plus signed-in account/data deletion requests and Admin review. Existing authorization and security checks still apply.
- Premium remains off by default. An assigned Studio tier applies even while it is off. Billing and payment activation remain unavailable; other proposed paid benefits and featured placements are not enabled.

## Still unavailable

Full account erasure, legal-hold enforcement and backup reconciliation are not implemented. The withdrawn-snapshot deletion prototype remains Development-only. Request review and manual-completion recording do not delete an account, notify a user or independently prove fulfillment. An approved, tested manual handling process is needed before taking real requests. Automatic retention is not scheduled.

## Before a real deployment

1. Have the privacy lead and qualified legal reviewer approve retention, identity verification, holds, Studio ownership, supported deletion methods, backup handling and response deadlines. See `MANUAL_PRIVACY_PROCESS.md`. Do not use ad hoc deletion commands on real data.
2. Verify production configuration, trusted proxies, HTTPS, domain routing, email delivery, persistent protected Data Protection keys, storage and backups using `deploy/OPERATIONS.md`. Review public legal and contact details.
3. Build and run the complete tests, including the non-skipped PostgreSQL tests on a disposable database. Review and apply migrations against the intended target after backup. Exercise real authorization, end-to-end, concurrency, deadlock and load behavior in a safe staging environment before release.
4. Confirm monitoring, abuse controls, security and privacy review, and a named operator for deletion requests before allowing real users.

Earlier local results: build succeeded, no migrations were shown pending, 42 of 43 PostgreSQL tests passed in the full run and the remaining test passed alone after a database-creation timeout. These results predate the current changes and do not establish a clean full-suite run. The newer subscription tests have not been run here.
