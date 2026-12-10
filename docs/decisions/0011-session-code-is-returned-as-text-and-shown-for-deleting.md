# 0011: The session code is returned as text and shown in the delete dialog

- **Status:** Proposed
- **Date:** 2026-12-10
- **Area:** Sessions
- **Source:** Issue #729
- **Supersedes:** —

## Context

A session is deleted only when its database id and its session code match. The session code is the game's unsigned
64-bit session id, but no session endpoint returned it and the web app's delete dialog read it into a number field
and sent it as a JavaScript number, which keeps only 53 bits: a typical code arrived changed and the delete answered
`false`. The issue asks for deletion "with a code the user can see". Only the code of the running session is
readable today, through the live session data (`sessionGameId`); no endpoint returns the code of a stored session. The
app has no login and the service allows every origin ([Web API](../areas/web-api.md)), so the unguessable code is what
keeps an anonymous caller, or a web page a user opens, from deleting past sessions; any client that can show the code
to the user can show it to every caller.

## Options considered

1. **Return the code as a JSON string on every session item; the dialog shows it and the user types it** — exact in
   every client, keeps the typed confirmation, one new field on the shared session contract.
2. **As option 1, but the dialog fills the input with the code** — one click less, but the typed confirmation that
   keeps a click on the wrong row from deleting it is gone.
3. **Delete by database id only** — simplest client, but the route changes and the check against a stale page goes.
4. **Keep a JSON number and parse it with `BigInt` in the app** — the browser's JSON parser has rounded the value
   before the app sees it; every other client would have the same problem.
5. **Keep the code unpublished** — past sessions stay protected, but the app cannot delete a session with a code the
   user can see, which the issue asks for.
6. **Publish the code and restrict cross-origin access in the same change** — closes the cross-site path, but changes
   the deployment configuration (allowed origins) beyond this issue; proposed as a follow-up issue.

## Decision

`GET api/Sessions`, `Session/{id}` and `SessionsOfTrack/{trackId}` return the session code as `sessionCode`, a string
of its decimal digits, and the delete dialog shows it and sends the digits the user typed as text (option 1). What the
endpoints return and how the dialog behaves is in [Sessions](../areas/sessions.md) and [Web app](../areas/web-app.md).

## Consequences

- Every client, and every web page a user on the network opens (the service allows every origin), can read the
  session list and delete every session, emptying its championship slots; before, only the running session's code was
  readable. The code now confirms the choice; it no longer protects. This risk is accepted only with the Product
  Manager's answer.
- The field is read from text too, so the session list round-trips through the HybridCache serializer unchanged.
- The demo data carries a made-up code above 2^53, so the demo shows the exact digits.
