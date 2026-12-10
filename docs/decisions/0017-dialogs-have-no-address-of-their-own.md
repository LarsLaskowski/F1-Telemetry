# 0017: Dialogs have no address of their own

- **Status:** Proposed
- **Date:** 2026-12-10
- **Area:** Web app
- **Source:** Issue #731, Issue #760
- **Supersedes:** —

## Context

The web app registered the session details, car telemetry, delete session and create championship dialogs as pages
(`#/showsession`, `#/cartelemetry`, `#/deletesession`, `#/createchampionship`). Each of them reads the data of the
dialog that opens it (the session, the dialog reference), so opened from its address it fails before it shows
anything. No link of the app leads to these addresses; the pages open the dialogs themselves. The app had no route
for an address that names no page, so such an address left the page empty.

## Options considered

1. **Support direct links** — each dialog reads a session id from the address and works without a dialog around it.
   Four components get a second entry path; the session details are already reachable as a page
   (`#/lastsession?session=<id>`), and a second way into the delete form adds nothing a user asked for.
2. **Remove the four routes only** — the dialogs keep working, but an old or mistyped address still leaves an empty
   page.
3. **Remove the four routes and send every address without a page to Home** — the dialogs keep working and no
   address leaves the app empty.

## Decision

The four dialogs are opened only from their pages and have no route; every address that matches no page redirects to
Home (option 3). The addresses the app offers are in [Web app](../areas/web-app.md).

## Consequences

- A bookmark of one of the four addresses now opens Home instead of an empty page.
- A future wish to link a session's details directly uses `#/lastsession?session=<id>`; giving a dialog its own
  address again means option 1 for that dialog.
