# Versioning

## Version number

The API version is `info.version` in [`reference/openapi.yaml`](../reference/openapi.yaml) and follows
**semantic versioning**:

| Change | Example | Version step |
|---|---|---|
| Fix in documentation or behaviour that matches the spec | Example corrected | patch (1.1.**1**) |
| Backwards-compatible addition | New optional parameter `offset`, new error `code`, new response header | minor (1.**2**.0) |
| Breaking change | Field removed or renamed, status code changed, required parameter added | major (**2**.0.0) |

Changes are listed in the [changelog](../CHANGELOG.md).

## Compatibility rules for clients

* Ignore unknown JSON fields (new fields are added in minor versions).
* Treat unknown `code` values like the generic error for their HTTP status.
* Do not depend on the order of fields or on the text of `title` / `detail`.

## Breaking changes

The current API (1.x) has no version in the URL: there is one deployment per experiment and every client is
built from this repository. If a breaking change becomes necessary:

1. The new endpoints are published under `/api/v2/...`; `/api/...` stays as version 1.
2. Version 1 responses get `Deprecation: true` and `Sunset: <date>` headers (RFC 8594) for at least one
   release before removal.
3. The changelog and this page describe the migration.

## How the specification is versioned

The specification is a file in Git: every change goes through a commit and CI (`redocly lint`, the example
checker and the contract test). A release is a Git tag `api-v<version>` on the commit that sets `info.version`.
