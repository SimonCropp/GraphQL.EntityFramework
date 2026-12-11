# Security Policy


## Supported Versions

Only the latest major version receives security fixes. A fix is released as a new version on NuGet. Older major versions are not patched.


## Reporting a Vulnerability

Do not open a public issue, discussion, or pull request for a vulnerability.

Report it privately through GitHub: on the [Security tab](https://github.com/SimonCropp/GraphQL.EntityFramework/security) choose **Report a vulnerability**, or go straight to the [advisory form](https://github.com/SimonCropp/GraphQL.EntityFramework/security/advisories/new).

Include:

 * The affected versions.
 * A minimal reproduction: the model, graph types, filters, and GraphQL query, with the result expected and the result returned. A failing test in the style of [src/Tests/IntegrationTests](/src/Tests/IntegrationTests) is ideal.
 * The impact: what a caller can read or do that they should not.


## What Counts as a Vulnerability

[Filters](/docs/filters.md) are used for authorization, so getting around one is treated as a vulnerability. For example:

 * A query that returns a row or value a filter should remove.
 * A `where`, `orderBy`, or `ids` argument that gets past the checks described in [Where and OrderBy Paths](/docs/filters.md#where-and-orderby-paths).

The following are not vulnerabilities in this library:

 * The limits documented in [Where and OrderBy Paths](/docs/filters.md#where-and-orderby-paths), such as `totalCount` and paging counting rows before the filters run, or guessing keys one at a time.
 * Problems in an application's own filters, resolvers, or configuration.
 * Vulnerabilities in dependencies such as GraphQL.NET or EF Core. Report those to their projects.


## What Happens Next

Reports are handled by the maintainer as time allows, so there is no fixed response time. A confirmed issue is fixed privately, then published as a GitHub security advisory, with a CVE where warranted. The reporter is credited unless they ask not to be.
