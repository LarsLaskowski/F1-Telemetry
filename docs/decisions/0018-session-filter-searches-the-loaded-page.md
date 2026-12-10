# 0018: The session filter searches the loaded page

- **Status:** Accepted
- **Date:** 2026-12-10
- **Area:** Web app
- **Source:** Issue #731
- **Supersedes:** —

## Context

The Sessions page loads the stored sessions page by page from `GET api/sessions` (15, 30 or 50 per page). Its
*Filter* field filtered a table source the table was not bound to, so typing changed nothing. The endpoint takes no
search parameter, and its answer is cached under a change counter ([0004](0004-session-list-cache-keyed-by-a-change-counter.md)).

## Options considered

1. **Filter the rows of the loaded page in the browser** — no server change; a session on another page is not found
   until that page is loaded.
2. **A search parameter on `GET api/sessions`** — finds sessions on every page, but changes the endpoint, its cache
   key, the query on three database providers and the demo's answers; a feature of its own.

## Decision

The filter matches the rows of the loaded page by part of the text the table shows (option 1) and stays applied when another
page is loaded. The matched fields are in [Web app](../areas/web-app.md); a search across all sessions is left to a
follow-up issue.

## Consequences

- Filtering needs no request and works in the demo unchanged.
- A user who looks for a session on another page has to page through; the follow-up issue would revisit this.
