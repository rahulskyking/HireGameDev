# Supported salary currencies

`SupportedCurrencies` is a version-controlled, English-labelled catalog for **new** salary entries; it is not yet wired to user-facing forms. A stored historical salary must remain readable if a code is no longer supported for new entries. No exchange rates or automatic currency conversions are provided.

The initial catalog was derived from the tender currencies in Unicode CLDR as distributed by Babel 2.18.0, using territory tender status on 2026-10-23. CLDR data can lag real-world changes: the withdrawn Bulgarian lev (BGN) was removed after review. The list is a supported product catalog, not a guarantee of every currency's current legal or payroll status.

Before release and periodically thereafter, a maintainer must compare the catalog with current ISO 4217/CLDR currency changes, review additions and withdrawals, update names and tests, and review any region-specific restrictions. Do not delete or rewrite currency codes on historical records when updating this catalog. References: <https://cldr.unicode.org/> and <https://www.iso.org/iso-4217-currency-codes.html>. Unicode and Babel notices are in `docs/licenses/`.
