> Update: request intake and Admin review are enabled in all environments by the owner’s request. Snapshot deletion remains Development-only; this does not establish production readiness. See `FREE_RELEASE_READINESS.md`.

# Manual privacy process — first-release preparation

**Status: not ready for production or real personal data.** This is an internal working procedure, not legal advice or proof of compliance. The application does not yet provide complete account erasure, legal holds, a retention scheduler, a backup reconciliation workflow, or a verified fulfillment mechanism. Do not claim a request has been completed merely because it was reviewed. Automatic retention is deferred; this does not defer privacy responsibilities.

## Before accepting real data

A product owner and qualified privacy/legal reviewer must approve and document:

- A named privacy lead and backup, restricted case-tracking location, support channel, identity-verification method and actual response deadlines. Existing public grievance text and configured commitments require legal/operational review; do not assume they are compliant or achievable.
- Purpose and retention period for each category, including records required for legal, fraud, employment or accounting reasons; exceptions and retention holds; and who can authorize or lift a hold. The proposed application snapshot period below is not legal approval for every record or request.
- A supported, tested erasure method for each data store and linked record. The current app **cannot fulfill full account erasure** and foreign keys can restrict deleting an account; no ad hoc production SQL or unregistered deletion prototype is approved. Decide how to handle Studio ownership, teams, applications and other linked records.
- Backup and log inventory, who controls each copy, documented expiry, access restrictions, safe restoration and reconciliation before restored data is used. Confirm any vendor/export/third-party retention and whether specific erasures can be propagated. Do not promise individual deletion from immutable backups unless the backup owner confirms it.
- Access-control, security, audit, incident-response and operational review. Verify the request channel exists and is monitored outside Development. The request intake and Admin review are enabled in code across environments, but are not yet approved or operationally ready for real requests.

If these conditions cannot be met, do **not** expose the Development application/erasure workflow for real personal data. Public browsing does not eliminate the need to assess data collected by registrations, Studio accounts, logs and other enabled features.

## Data inventory to confirm per deployment

This is an engineering starting point, not an exhaustive inventory. Identify actual systems, locations, controllers, copies and retention dates before launch:

| Category | Current implementation / check |
| --- | --- |
| Identity and contact | Identity `users`, roles, sign-in and consent records; Candidate and Studio profile data, settings, work history, skills, portfolio links and Studio team records. |
| Applications | `applications`, `application_snapshots` (submitted Candidate/job JSON, screening information and phone), status history and consent metadata. A withdrawn application loses Studio access but remains stored unless its snapshot is explicitly deleted using the Development-only Candidate flow. |
| Activity and audit | Saved jobs, blocks, job and search usage, resume parse metadata, security/application audit events and request records. A search fingerprint is a hash, not necessarily anonymous data. Audit reasons must never contain identity documents, screening answers or sensitive case details. |
| Files and communications | The configured local storage root (default `App_Data/uploads`, outside `wwwroot`), private Candidate media and public Studio logos; email delivery and Development email previews; operational logs. Confirm the active provider and actual deployment configuration; R2 is supported when explicitly configured. |
| Copies outside the app | Database and storage backups, restored copies, monitoring, access logs, support exports, provider systems and any Studio downloads. Their locations and expiry are not automatically known to the application. |

A snapshot is not the same as a Candidate's live profile. Deleting one does not necessarily remove the other, audit entries, backups or copies outside the platform. The Candidate's Development-only withdrawn-snapshot deletion is not account deletion and does not cover backups or legal holds.

## Manual request procedure

1. **Intake and ownership.** Record the received time and assign a privacy reviewer. Keep the request ID and minimum status metadata in a restricted case tracker, with an owner, next action and review deadline. The app displays requests in pages of 100 per review filter but has no notification, assignment, SLA, detailed case management or escalation; the case tracker must cover these gaps. Different submissions can be duplicates—investigate rather than silently merge or close them.
2. **Verify and scope.** Authenticate the requester using an approved channel. Avoid collecting additional sensitive information unless necessary. Confirm which account and request is involved. Consider shared Studio ownership, dependencies and obligations before taking action. Ask the privacy lead about any hold or unresolved retention rule; stop if uncertain.
3. **Inspect linked records.** In Development, the Admin request detail page shows a partial, live overview of Candidate/profile references, applications, snapshots, Studio ownership, jobs and some other records. It is not exhaustive or a deletion eligibility check. Ownership needs an approved plan and does not authorize deleting the Studio. Check all other data stores and holds separately.
4. **Acknowledge review separately.** In Development, the Admin can mark a request reviewed with a short non-sensitive reason. The reviewed list remains accessible. This is an audit of review only: it is not deletion, completion, notification or a guarantee that an external case exists.
5. **Inventory and resolve.** Identify each relevant live, storage, provider, log, export and backup copy and its owner. Use only approved, tested administrative methods with the required authorization and hold checks. Because full deletion and legal holds are not implemented, escalate the request and do not represent it as fulfilled until supported methods and policy are approved. Do not bypass database restrictions or run arbitrary destructive commands.
6. **Backups and restoration.** Record backup owner, retention/expiry and any legally approved exception in the restricted case. Reconcile a restored backup against a protected deletion/hold ledger before it can serve users. Do not copy personal details into audit reasons; a future reconciliation ledger needs its own access and retention controls.
7. **Communicate and follow through.** Send an accurate acknowledgment and outcome through the approved channel; specify any retained records or pending backup expiry when appropriate. Keep the case open for unresolved actions and escalations. Once verified, an Admin may record a manual completion attestation with a non-sensitive reason or case reference; this does not itself perform or independently certify deletion. Follow up separately on permitted retained data and backup expiry. If the account is deleted, its request may no longer appear in the joined Admin list or the user's history, so keep the authorized restricted case record.

## Application snapshot retention

The earlier product proposal is **12 calendar months from the earliest applicable withdrawal, closure, removal or expiry**, subject to renewal rules and legal review. It concerns application snapshot details, not automatically every account record; retained application links and status history may still be personal data. There is no enabled automatic scheduler and no approved production manual purge path. A future purge must recheck current state and holds atomically, preserve required evidence only when approved, and handle failures and backups. Until then, no real applications should be accepted through this Development-only workflow.

## Release-two follow-up

Design a bounded, disabled-by-default retention worker and supported erasure/hold workflow, with transaction and race protections, audit without sensitive content, monitoring, retry handling and backup reconciliation. Enable only after legal, privacy, operational and PostgreSQL verification. Do not treat a database migration, a successful review click or a green test suite as legal clearance.

The Development request detail page can record a non-sensitive reference indicating that backup follow-up or communication was documented in the restricted case record. It does not send a message, delete a backup, verify execution, set a reminder or provide a complete history. A Development-only Admin action can delete an individual withdrawn application snapshot after request review, explicit confirmation and an operator's legal-hold check. It does not delete the account, live profile, history, consent metadata, files or backups, and is not approved for real data. Legal holds, ownership transfer and full account/file deletion have not been implemented or verified.
