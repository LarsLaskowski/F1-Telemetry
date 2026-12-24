# 0032: The accepted host names are an opt-in list

- **Status:** Proposed
- **Date:** 2026-12-24
- **Area:** Web API
- **Source:** Issue #824
- **Supersedes:** —

## Context

A web page whose name is rebound to the service's address (DNS rebinding) is same-origin for the browser. It passes the
rules of [0030](0030-cross-origin-access-is-an-allow-list.md) and
[0031](0031-web-pages-need-a-connection-token-for-live.md) and can read and change everything, since the API has no
authentication. Only the requested host name still shows that the page is foreign.

The service cannot know the names it is opened under: the README recommends a reverse proxy or tunnel, whose name only
the operator knows. The web app's proxy passes the requested name on, so the service sees it there as well.

## Options considered

1. **A list of host names that checks nothing until it is set.** Breaks no installation, but one that sets nothing stays
   open to DNS rebinding.
2. **Checked by default: IP addresses, `localhost`, names without a dot and reserved local endings, every other name
   listed.** Such names cannot be rebound, so every installation would be protected. One opened under a public name, or
   one a router hands out, stops working after the update until its name is listed.
3. **Document the `AllowedHosts` setting ASP.NET Core already reads.** Needs no code. An operator who forgets
   `localhost` turns both Docker health checks unhealthy, `0.0.0.0` or `*` silently switches the check off, a URL in the
   list silently matches nothing, and the name does not follow the other variables.
4. **A check of our own instead of the framework's.** Allows any answer and log text, but repeats a maintained security
   control.
5. **A second list for the web app image.** That image serves only its public static files itself; everything else goes
   through the service's check. Two lists would have to be kept in step.

## Decision

Option 1, decided by the Product Manager: `F1SERVER_ALLOWED_HOSTS` lists the accepted host names for the service, and
without it every name is accepted. The framework's host filter does the check. The rules are in
[Web API](../areas/web-api.md#accepted-host-names).

## Consequences

- The default stays open to DNS rebinding, so nothing may rely on this protection being active; showing the session code
  (issue #756) cannot.
- A set variable never falls back to accepting every name: with only invalid entries just the local names remain.
- Behind a proxy that replaces the requested host, the service sees the proxy's name and cannot recognize a foreign one.
- It is no access control: a client outside a browser sends any host it likes.
- Checking by default later would be a breaking change of its own.
