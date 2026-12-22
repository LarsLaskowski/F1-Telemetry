# 0011: The session code of a stored session stays unpublished

- **Status:** Accepted
- **Date:** 2026-12-10
- **Area:** Sessions
- **Source:** Issue #729
- **Supersedes:** —

## Context

A session is deleted only when its database id and its session code match. The session code is the game's unsigned
64-bit session id. The web app's delete dialog read it into a number field and sent it as a JavaScript number, which
keeps only 53 bits, so a typical code arrived changed. The issue asks for deletion "with a code the user can see".
Only the code of the running session is readable today, through the live session data (`sessionGameId`); no endpoint
returns the code of a stored session. The app has no login and the service allowed every origin at the time
([0030](0030-cross-origin-access-is-an-allow-list.md) limits it since), so the unguessable code is what keeps an
anonymous caller, or a web page a user on the network opens, from deleting past sessions. Any endpoint that shows the
code to the app's user shows it to every such caller.

## Options considered

1. **Return the code on every session item and show it in the dialog** — deletion from the app works, but every
   client, and every web page a user on the network opens, could read the session list and delete every session,
   emptying its championship slots.
2. **As option 1, and restrict cross-origin access in the same change** — closes the cross-site path, but changes the
   deployment configuration (allowed origins) beyond this issue, and any caller on the network could still delete.
3. **Keep the code unpublished; the dialog sends a typed code as text** — past sessions stay protected and a known code
   now arrives exactly, but the app still offers no way to see the code.

## Decision

No endpoint returns the code of a stored session; the delete dialog sends the code the user typed as text, unchanged
(option 3, the Product Manager's choice). Showing the code is split into a follow-up issue that restricts who may call
the API first. The dialog's behavior is in [Web app](../areas/web-app.md).

## Consequences

- Deleting from the app stays unusable in practice until the follow-up issue is done: a user needs a code obtained
  outside the app.
- The id and code match remains the only thing between an anonymous caller and the deletion of a past session; a
  later change that publishes the code has to replace that protection or record that it gives it up.
