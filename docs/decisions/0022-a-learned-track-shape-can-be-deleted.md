# 0022: A learned track shape can be deleted through the API

- **Status:** Accepted
- **Date:** 2026-12-11
- **Area:** Track shapes
- **Source:** Issue #693
- **Supersedes:** —

## Context

A stored track shape was never replaced, changed or deleted by the server, so a bad outline could only be removed
by deleting database rows by hand. Every endpoint is reachable without authentication
([Web API](../areas/web-api.md)), and the service is meant for a private network.

## Options considered

1. **`DELETE api/Tracks/Track/{trackId}/Shape/{gameVersionId}`, anonymous, without cross-origin access**
   (`[DisableCors]` on the action); the next recorded session learns the outline again. Unlike the session delete,
   which needs the unpublished session code ([0011](0011-the-session-code-stays-unpublished.md)), it needs no
   secret, so it is kept away from web pages of other origins.
2. **The same endpoint under the any-origin CORS policy** of that time
   ([0030](0030-cross-origin-access-is-an-allow-list.md) replaced it), stated as it is. Any web page a user on the
   network opens could delete every learned shape, with the track ids readable from `GET api/Tracks`. Rejected in
   Security's plan review.
3. **Automatic relearning or replacing of a shape** (by age or by a quality measure). Needs a quality measure the
   issue does not define and silently changes outlines users rely on; out of scope.
4. **Points deleted by an explicit second statement in a transaction.** Works on the in-memory test database too,
   but adds a repository for the points; the database removes them with the shape anyway (`ON DELETE CASCADE` in
   the migrations of all three providers).
5. **Existence check before the delete.** Two concurrent deletes could both answer `204`; the rows the delete
   removed decide instead.

## Decision

Option 1. One set-based delete of the shape row decides the answer: `204` when it removed a row, `404` when none,
`500` when it failed. The database deletes the points with it. The endpoint has no authentication, like every other
endpoint, but grants no cross-origin access: a cross-origin preflight gets no `Access-Control-Allow-Origin`.

## Consequences

Everyone who can reach the service directly (a script, the web app's same-origin proxy) can delete a shape; a web page
of another origin cannot, because a `DELETE` always needs a preflight. A deleted shape is learned again only by a later
recorded session with two completed laps on that track and game version
([0021](0021-track-shapes-are-stored-on-two-completed-laps.md)); for a game version no longer played it is lost
unless its recordings are replayed. A future web app control for the delete must call it same-origin. On the
in-memory test database the points are not removed with the shape, so the cascade is checked against the model, not
by a delete test. A live map already showing the outline keeps it until it reloads.
