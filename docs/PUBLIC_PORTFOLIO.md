# Candidate public portfolio

The portfolio is independent of studio discoverability and is unpublished by default. Candidates save an explicit section selection, preview the saved selection, and publish or unpublish from Candidate > Public profile. Name is required because it is also included in the stable readable URL; other sections are optional. Selected sections reflect the current profile, including future additions, as explained before saving. Changes to a live selection take effect immediately.

Only the dedicated public projection is rendered. Phone, email, compensation, application data and account settings are never projected. Candidate-provided text, links and work descriptions can themselves contain personal information and must be reviewed by the candidate. Game-credit NDA masking is retained. Public and preview responses, including photo responses, are no-store and carry `X-Robots-Tag: noindex, nofollow, noarchive`. Noindex is a request to cooperating crawlers, not a guarantee of secrecy; recipients can copy or reshare content. Public photo reads require the profile to be published, the photo section selected, and the owner active and not deleted.

## Deployment and verification

This feature requires migration `20261130090000_CandidatePublicPortfolio`. Back up and verify the target database, then apply all intended pending migrations using the repository's documented EF command. Deploy the migration and app together. Before production, run .NET tests and PostgreSQL integration tests, then manually verify anonymous access, preview, field choices, editing live data, unpublish (including the photo URL), account deactivation/deletion, NDA masking, theme and mobile layout. This feature does not add a public candidate directory or a contact workflow.
