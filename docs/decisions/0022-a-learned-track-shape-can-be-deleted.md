# 0022: A learned track shape can be deleted through the API

- **Status:** Proposed
- **Date:** 2026-12-11
- **Area:** Track shapes
- **Source:** Issue #693
- **Supersedes:** —

## Context

A stored track shape was never replaced, changed or deleted by the server, so a bad outline could only be removed
by deleting database rows by hand. Every endpoint is reachable without authentication
([Web API](../areas/web-api.md)), and the service is meant for a private network.

## Options considered

1. **`DELETE api/Tracks/Track/{trackId}/Shape/{gameVersionId}`, anonymous like the other changing endpoints**; the
   next recorded session learns the outline again. Matches the existing session delete.
2. **Automatic relearning or replacing of a shape** (by age or by a quality measure). Needs a quality measure the
   issue does not define and silently changes outlines users rely on; out of scope.
3. **Points deleted by an explicit second statement in a transaction.** Works on the in-memory test database too,
   but adds a repository for the points; the database removes them with the shape anyway (`ON DELETE CASCADE` in
   the migrations of all three providers).
4. **Existence check before the delete.** Two concurrent deletes could both answer `204`; the rows the delete
   removed decide instead.

## Decision

Option 1. One set-based delete of the shape row decides the answer: `204` when it removed a row, `404` when none,
`500` when it failed. The database deletes the points with it. The endpoint has no authentication, like every other
endpoint.

## Consequences

Everyone who can reach the service can delete a shape; under the any-origin CORS policy a preflighted `DELETE` from
another site passes, as it does for the session delete. The loss is bounded: the shape is learned again in the next
recorded session. On the in-memory test database the points are not removed with the shape, so the cascade is
checked against the model, not by a delete test. A live map already showing the outline keeps it until it reloads.
