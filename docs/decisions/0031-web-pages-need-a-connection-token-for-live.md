# 0031: A web page needs a connection token to open the live hub

- **Status:** Accepted
- **Date:** 2026-12-24
- **Area:** Web API
- **Source:** Issue #823
- **Supersedes:** —

## Context

CORS does not apply to WebSockets, so a web page of any origin could open `/live` and read the live data, the running
session's code included ([0030](0030-cross-origin-access-is-an-allow-list.md)). A browser sends the page's `Origin` with
the handshake, but the service cannot compare it with its own address: the web app's proxy passes the host without its
port, and an outer reverse proxy may replace it. The default deployment names its origin nowhere.

SignalR's clients negotiate first: a `POST` whose answer holds a random connection token, which they then pass in the
address of the connection. The browser lets a page read that answer only when it is same-origin or CORS allows its
origin. Only a WebSocket may skip the negotiation; the other transports always need the token.

## Options considered

1. **Require the connection token of every request that carries an unlisted `Origin`.** The browser itself decides who
   is same-origin, by the address the user opened, so it works behind any proxy, without configuration and with every
   released version of the web app. A web page that skips the negotiation has to be listed.
2. **Compare `Origin` with the requested host**, with the web app's proxy passing host and port on. Breaks the web app
   behind an outer proxy that replaces the host, and with a web app image older than the service.
3. **Accept listed origins only.** Breaks every default deployment until its operator lists the web app's origin.
4. **Check `Sec-Fetch-Site`.** Browsers leave it out on plain HTTP to a network address, the usual deployment.
5. **Require the token of every client, with or without `Origin`.** Would also hold behind a proxy that removes
   `Origin`, but breaks clients outside a browser that connect directly, which no rule here is meant to restrict.
6. **A token of our own.** Repeats what the negotiation already provides and needs a change of the web app.

## Decision

Option 1: a request to the hub without a connection token is refused when its `Origin` is not an allowed one. The rules
are in [Web API](../areas/web-api.md#cross-origin-access).

## Consequences

- The web app has to keep negotiating; SignalR's `skipNegotiation` would lock it out behind its proxy.
- A web page that skips the negotiation, also one served from the service's own address, stops working until its origin
  is listed.
- The protection rests on CORS: allowing every origin would hand the token to every page.
- The negotiation itself stays open to every origin, because the service cannot tell the web app there; its answer is
  unreadable for a foreign page.
- The token is not bound to a client. Whoever can fetch one outside a browser reaches the hub directly anyway.
- DNS rebinding makes a foreign page same-origin and still passes, as for the rules of 0030, unless the operator lists
  the accepted host names ([0032](0032-accepted-host-names-are-an-opt-in-list.md)).
