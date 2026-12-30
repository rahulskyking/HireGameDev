# Cloudflare R2 image storage

The application supports `Storage:Provider=CloudflareR2` for candidate avatars and studio logos through the existing storage interface. Local remains the default. Switching a deployment with existing local images does not migrate them; copy and verify both object trees before cutover. For a fresh installation there are no existing files to migrate.

## Setup

1. Enable R2 in Cloudflare and create **two distinct buckets**: one for private candidate photos and one for public-intended assets such as studio logos. Keep **both buckets private**: do not enable public access, an `r2.dev` URL, or a public custom domain on either bucket. The app serves public-intended objects through `/Media/Public/...`; candidate photos remain behind the existing candidate-media authorization and public-profile consent checks.
2. Create an R2 S3 API token with object read/write/delete permissions limited to those two buckets. Keep the account ID, access key ID and secret key out of Git, client code, logs and chat. See Cloudflare's current R2 API token documentation for the dashboard steps and scope options.
3. Configure these settings in the application's protected **server environment** (for systemd, `/etc/hiregamedev/hiregamedev.env` with restricted ownership and permissions). Use actual account/bucket names and credentials there, not in the repository:

   - `Storage__Provider=CloudflareR2`
   - `Storage__CloudflareR2__AccountId` (32-character account ID)
   - `Storage__CloudflareR2__AccessKeyId`
   - `Storage__CloudflareR2__SecretAccessKey`
   - `Storage__CloudflareR2__PrivateBucket`
   - `Storage__CloudflareR2__PublicBucket`

   The endpoint is derived from the account ID over HTTPS. If `Storage__CloudflareR2__ServiceUrl` is set, it must exactly match `https://<account-id>.r2.cloudflarestorage.com`. `PublicBaseUrl` is not used; do not use it to expose either bucket. Restart after changing settings. Misconfigured R2 settings cause startup to fail; do not switch the provider until both buckets and credentials are ready.
4. In staging, build and run the .NET tests, then test with **real R2 buckets**: upload, view, replace and delete a candidate photo and studio logo; verify objects land in the right buckets and deletions work. Test an unauthenticated direct candidate-avatar request and public-profile photo before publishing, after publishing, and after unpublishing. Test a storage outage and invalid credentials. Verify anonymous direct bucket access fails for both buckets. Only switch production after these pass.

## Operations and privacy

The S3 adapter uses HTTPS and Cloudflare's AWS SDK compatibility settings for uploads. It never returns a direct R2 URL. Images remain subject to the existing processing, authorization, retention and deletion policies; R2 is not itself an account-erasure solution. Confirm token scope, region/data-location obligations, audit access and off-site recovery with the privacy lead. Keep an independent recovery plan for uploaded objects as well as database backups, and test it. Bucket exposure, configuration, successful uploads and deletion cannot be proven from source code alone.

R2 storage and operations may incur charges; confirm the current Cloudflare pricing, account requirements and usage alerts directly before enabling. Do not post credentials in issues or chat. Rotate any credential accidentally disclosed.
