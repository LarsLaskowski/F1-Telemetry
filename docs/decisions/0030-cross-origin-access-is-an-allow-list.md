# 0030: Cross-origin access is an allow-list that is empty by default

- **Status:** Accepted
- **Date:** 2026-12-22
- **Area:** Web API
- **Source:** Issue #757
- **Supersedes:** —

## Context

The API has no authentication, and its CORS policy allowed every origin, so any web page a user on the network opened
could read all data and call almost every changing endpoint. The recommended deployment needs no cross-origin access:
the web app's proxy makes every call same-origin. Only a deployment with `F1SERVER_URL` set does, and only its operator
knows the origin.

A CORS policy alone does not refuse a request; it only withholds the answer, or the permission a preflight asks for. A
browser sends a `POST` without a body, or with a form or plain text body, without a preflight. Assigning a session to a
championship is such a `POST`, also when it goes through the web app's proxy. The service cannot tell its own web app by
the origin there: the proxy passes the host without its port, and an outer reverse proxy may replace it.

## Options considered

1. **An allow-list of origins, empty by default, and a refusal of `POST` requests a browser sends without a
   preflight** (an `Origin` that is not listed and no JSON content type). The web app already sends JSON with every
   `POST`, so it works unchanged through any proxy, also in an older version. Deployments with `F1SERVER_URL` have to
   name their web app's origin.
2. **The allow-list only.** Leaves the assignment of a session open to every web page, which the issue names.
3. **Every origin while nothing is configured, with a warning.** Breaks no deployment, but leaves the default as open
   as before, and showing the session code (issue #756) could not rely on it.
4. **Refuse every request whose `Origin` is neither listed nor the request's own host.** Would cover the `/live` hub
   too, but breaks the web app behind a reverse proxy that replaces the host.
5. **Change the assignment to `PUT`**, which always needs a preflight. Breaks the existing web app and other clients and
   protects no later `POST` endpoint.

## Decision

Option 1: `F1SERVER_ALLOWED_ORIGINS` lists the origins that get cross-origin access, none when it is not set, and a
controller `POST` from an unlisted origin without a JSON content type is refused. The rules are in
[Web API](../areas/web-api.md).

## Consequences

- A deployment that sets `F1SERVER_URL`, or a browser dashboard of another origin, stops working after the update until
  its origin is listed: a breaking change for them.
- Every later `POST` endpoint is covered without a step of its own, and the web app has to keep sending JSON with it.
- CORS does not apply to WebSockets, so the allow-list alone leaves `/live` open to a web page of another origin;
  [0031](0031-web-pages-need-a-connection-token-for-live.md) closes that.
- DNS rebinding makes a foreign page same-origin and passes both rules; only a check of the requested host
  stops it, which [0032](0032-accepted-host-names-are-an-opt-in-list.md) adds as an option.
- It is no access control: a client outside a browser reaches everything as before.
- Deleting a track shape keeps granting no origin access
  ([0022](0022-a-learned-track-shape-can-be-deleted.md)).
