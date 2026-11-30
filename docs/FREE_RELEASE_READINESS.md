# Free release: current boundaries

This is a release checklist, not an approval to launch. Confirm the actual deployment and get privacy/legal review before accepting real personal data.

## Available outside Development

- Public job browsing, Studio profiles, account/profile and Studio/job management are present. Production deployment, integrations and end-to-end flows still need verification.
- Paid billing is not implemented. Do not advertise a paid subscription or purchase flow.

## Still Development-only

- Applying to jobs, application review, recommendations and Candidate discovery. The production job page does not accept applications. Studio job pages now state this before publishing; listings are still publishable for browsing.
- Plan administration and deletion-request intake/review. The Development deletion controls do not provide full account erasure. Do not use Development as a shortcut to expose these features to real users.

## Before a real launch

1. The intended first release includes the full Candidate application and Studio hiring flow, not browsing-only. Complete the privacy, access, concurrency and operational work in `APPLICATION_WORKFLOW.md` before exposing it. A published listing currently has no in-app application path in production.
2. Approve and implement a workable privacy request, deletion and backup process for all real data collected, not just applications. See `MANUAL_PRIVACY_PROCESS.md`; the current manual-review screen does not itself delete accounts or send notifications.
3. Verify actual production configuration, trusted proxies, HTTPS, domain routing, email delivery, secure key persistence, storage and backups against `deploy/OPERATIONS.md`. Check public legal and contact details with the appropriate reviewers.
4. Run a fresh build and tests, including non-skipped PostgreSQL tests against a disposable database, and check migrations against the intended target database. Test the deployed end-to-end paths and accessibility, then perform security and operational review. New plan assignment, search quotas and switches still need dedicated concurrency coverage.

A previous local run built successfully and showed no pending migrations; 42 of 43 PostgreSQL tests passed in the full run, and the remaining test passed alone after a database-creation timeout. This does not establish a clean full-suite run, nor verify subsequent changes or production readiness.

## Added subscription coverage

`SubscriptionControls_ManualStudioOverrideAndConcurrentSearchQuota` exercises the switch, a manual Plus Studio override, removal of that override, and concurrent Candidate searches at a limit of one on disposable PostgreSQL. This test has not yet been run and does not cover all entitlement consumers, payment or privacy workflows.
