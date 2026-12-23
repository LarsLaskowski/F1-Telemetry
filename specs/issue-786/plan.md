# Plan: Find non-ASCII e-mail addresses and IPv6 addresses in demo:verify

Source: Issue #786
Tier: standard — the check of a tool command finds more (a behavior change); it keeps the maintainer from committing private data and is no guard against an attacker.
Security areas touched: none

## Problem / root cause

`emailPattern` in `F1ServerApp/demo/export-demo-data.mjs` (line 27) uses `\w` without the `u` flag, which covers ASCII
only, and `findAddresses` (line 589 ff.) knows only that pattern and `ipv4Pattern`: nothing looks for IPv6.

## Verified facts

| # | Claim | Evidence | Status |
| - | ----- | -------- | ------ |
| 1 | `a@bücher.de` is not found, `jörg@example.de` only as `rg@example.de` | `\w` in line 27: `ü` ends the domain before the required dot, `ö` ends the local part | confirmed |
| 2 | No IPv6 check exists | `findAddresses` reads two patterns only | confirmed |
| 3 | The class the issue names misses a decomposed letter (`u` plus a combining mark) and scripts that write vowels as marks | marks are `\p{M}`, not `\p{L}`; with `\p{M}` in the class the probe finds the decomposed `bücher.de` whole | confirmed |
| 4 | The patterns under *Approach* behave as AC1–AC5 say | scratch probe over the listed inputs with Node 22 | confirmed |
| 5 | The committed demo data holds no match of the new patterns | the same probe over `src/demo-data`: 129 files, 0 matches, 0.2 s | confirmed |
| 6 | `verify` reads raw JSON text, so a line break in a value stands as a backslash and `n` directly before an address | `JSON.stringify` in `writeJson`, `readFile` in `verify` | confirmed |
| 7 | A spec under `src/` can import an `.mjs` module of `demo/` that uses `node:net`, typed by a `.d.mts` beside it, without a new dependency | scratch copy: `npm test -- --watch=false` ran the probe spec, failed on a wrong expectation and on a wrong argument type | confirmed |
| 8 | A spec cannot import `node:` modules itself without a new dependency | no `@types/node` in `package.json`; `tsconfig.spec.json` lists only `vitest/globals` | confirmed |
| 9 | Records 0020 and 0025 are unreleased | neither file is in the tree of `v1.19.1`, the newest tag of `git ls-remote --tags origin` | confirmed |

## Acceptance criteria

- AC1: An e-mail address with Unicode letters in the local part or the domain is found whole, as kind
  `e-mail address`: `a@bücher.de`, `jörg@example.de`, the decomposed (NFD) form of `a@bücher.de`, `a@b.xn--p1ai`.
- AC2: What was found before is still found with the same kind and value (`max.kane+f1@mail.example.com`,
  `192.168.0.1` as `IPv4 address`), and what was allowed stays allowed: `127.0.0.1`, `0.0.0.0`, `1.2.3.4.5`,
  `999.1.1.1`.
- AC3: An IPv6 literal is found as kind `IPv6 address` with exactly the literal as value: `fe80::1`, `2001:db8::42`,
  `FE80::ABCD`, `2001:db8:0:0:0:0:0:42`, `::ffff:192.168.0.1`, `0:0:0:0:0:ffff:192.168.0.1`; also inside
  `[2001:db8::1]:4812`, `fe80::1%eth0`, `ip:fe80::1`, `at fe80::1.`, `fe80::1: timeout`, and directly after a JSON
  escape (a backslash and `n`, then `fe80::1`).
- AC4: `::1` and `::` are not reported; the long spelling `0:0:0:0:0:0:0:1` is.
- AC5: Text that is no IPv6 address is not reported: `00:01:23`, `1:23.456`, `2026-12-23T11:37:00`,
  `00:11:22:33:44:55`, `std::dead`, `a::bob`, `fe80::12345`.
- AC6: `demo:verify` passes on the committed demo data and ends with `<n> files checked, none of the <m> names and no
  e-mail, IPv4 or IPv6 address found.`; a folder holding `a@bücher.de` and `fe80::1` fails with exit code 1 and one line
  per finding (`<file> contains the IPv6 address "fe80::1"`).

## Tests per criterion

| AC | Test(s) | Test file |
| -- | ------- | --------- |
| AC1 | `AC1: finds e-mail addresses with Unicode letters` | `F1ServerApp/src/app/demo/address-finder.spec.ts` |
| AC2 | `AC2: finds ASCII e-mail addresses and IPv4 addresses as before`, `AC2: allows the local IPv4 addresses and other dotted numbers` | `F1ServerApp/src/app/demo/address-finder.spec.ts` |
| AC3 | `AC3: finds IPv6 addresses`, `AC3: finds an IPv6 address after a JSON escape` | `F1ServerApp/src/app/demo/address-finder.spec.ts` |
| AC4 | `AC4: allows only the short local IPv6 addresses` | `F1ServerApp/src/app/demo/address-finder.spec.ts` |
| AC5 | `AC5: ignores text that is no IPv6 address` | `F1ServerApp/src/app/demo/address-finder.spec.ts` |
| AC6 | manual: the Reviewer runs `npm run demo:verify -- --name "Max Kane"` in `F1ServerApp/` after *Frontend restore*, and again with `--out` on a scratch folder holding the two addresses | — |

AC2, AC5 and the allowed half of AC4 pass before the change; AC1, AC3 and the long spelling of AC4 fail on the skeleton.
The NFD input is built with `normalize('NFD')`; the JSON escape input is asserted to contain its backslash.
`::ffff:192.168.0.1` also yields its IPv4 part as before, so the AC3 test looks at the IPv6 findings only.

## Approach

Move the address constants and `findAddresses` out of the script into `F1ServerApp/demo/address-finder.mjs`; the script
imports it, and `verify` is otherwise unchanged. The patterns the probe confirmed:

```js
const emailPattern = /[\p{L}\p{M}\p{N}_.+-]+@[\p{L}\p{M}\p{N}_-]+\.[\p{L}\p{M}\p{N}_.-]+/gu;

const ipv6Pattern = /(?<!(?<!\\)[\p{L}\p{N}_])(?:(?:[\da-f]{1,4}(?::[\da-f]{1,4}){0,6})?::(?:(?:[\da-f]{1,4}:){0,5}(?:\d{1,3}\.){3}\d{1,3}|[\da-f]{1,4}(?::[\da-f]{1,4}){0,6})?|(?:[\da-f]{1,4}:){6}(?:\d{1,3}\.){3}\d{1,3}|(?:[\da-f]{1,4}:){7}[\da-f]{1,4})(?![\p{L}\p{N}_])/giu;
```

- The Dev may split the IPv6 pattern into named parts. Every IPv6 match is confirmed with `isIPv6` of `node:net`
  (group count, octets), then checked against the allowed list `::1`, `::`.
- The look-behind keeps `std::dead` out but lets a letter pass that belongs to a JSON escape; the embedded IPv4 form
  comes first in its alternation, otherwise the match would stop at its first octet. All repetitions are bounded.
- `ipv4Pattern` and its allowed list stay as they are. Findings keep the order e-mail, IPv4, then IPv6.
- Output: the finding line keeps its layout, the success line reads as in AC6. The header comment (`verify`) and the
  comment above `verify` name IPv6, too.

Early draft PR: no

## Options considered

1. **A plain module beside the script with a Vitest spec** — chosen: the patterns are where a mistake hides, and the
   committed data shows none of their forms.
2. **Change the patterns in the script and check by running it** (as 0020 had it) — smaller, but leaves AC1–AC5 without
   a regression test.
3. **Start the script from a spec** — needs `@types/node` as a new dependency (fact 8).
4. **A loose candidate pattern (hexadecimal digits, colons, dots) filtered by `isIPv6` alone** — misses `fe80::1.` and
   `fe80::1:`, whose trailing character becomes part of the candidate.

## Affected projects and types

| Project | Type / file | Change |
| ------- | ----------- | ------ |
| `F1ServerApp` | `demo/address-finder.mjs` | new: patterns, allowed lists, `findAddresses` |
| `F1ServerApp` | `demo/address-finder.d.mts` | new: its type declaration |
| `F1ServerApp` | `demo/export-demo-data.mjs` | imports the module, drops the moved code; success line, comments |

## Signatures (for the Dev's skeleton)

- `export function findAddresses(content: string): Array<{ kind: string; value: string }>;` in
  `demo/address-finder.d.mts`, implemented in `demo/address-finder.mjs`

The skeleton holds the moved code with today's e-mail and IPv4 behavior and the script's import of it, so only the new
behavior is red.

## Test files

`F1ServerApp/src/app/demo/address-finder.spec.ts` (new; Tester), run with *Frontend test*.

Existing test code that calls a changed signature: none.

Files no unit test can cover: `demo/export-demo-data.mjs` (needs a server or the file system; decision 0020). No
coverage exclusion follows: no measure includes `F1ServerApp`.

## Areas

`docs/areas/web-app.md` (+15 words), *Demo build*: the `demo:verify` rule.

## Documentation updates

Dev, after the code is green:

- `docs/areas/web-app.md`, *Demo build*: `demo:verify` fails on an e-mail address (Unicode letters included), an IPv4
  address other than `127.0.0.1` and `0.0.0.0`, or an IPv6 address other than `::1` and `::`.
- `F1ServerApp/README.md`, step 5 of *Demo (GitHub Pages)*: the same exceptions.

No change: `docs/ARCHITECTURE.md` (names the script and links the area document, lists no address kinds). The repository
has no changelog.

## Architecture check

No guarantee is touched; the script still fails closed (decision 0025) and checks more.

## Security considerations

- [x] Byte or length limits on parsed input: no limits.
- [x] Exceptions reaching a user-visible message: none new; findings print the matched address on the maintainer's
  console, as before.

## Decision records

Both unreleased, edited in place by the Lead with this plan:

- `docs/decisions/0020-the-demo-data-script-is-checked-by-running-it.md`: the address check becomes a tested module.
- `docs/decisions/0025-the-demo-data-script-fails-closed.md`: IPv6, and what the pattern match reports too much.

## Out of scope / follow-ups

Addresses hidden by an encoding (a `%40`, a letter written as a JSON Unicode escape) are not decoded: the script writes
letters as themselves.

## Challenge notes

The plan holds up. I found one minor objection and no major ones.

**Checked independently**
- **Patterns:** I ran the plan's two patterns plus `isIPv6` over nearly all AC1–AC5 inputs and about 25 extra ones on Node 22. The extras included CIDR, ports, zone ids, embedded IPv4, JSON escapes, adjacent addresses and MAC/fingerprint strings. Every AC input I ran behaved as its criterion says. I did not run `192.168.0.1`, `127.0.0.1`, `0.0.0.0`, `1.2.3.4.5` or `999.1.1.1`, because `ipv4Pattern` stays unchanged.
- **Fact 5:** confirmed. `src/demo-data` has 129 files and 0 matches of the new patterns.
- **Fact 7:** confirmed in a scratch copy of `F1ServerApp`. A spec under `src/app/demo/` importing `demo/address-finder.mjs` (which uses `node:net`, with a `.d.mts` beside it) builds and passes under `npm test -- --watch=false`: 21 files, 126 tests. I used a stub module, not the plan's full implementation.
- **Need:** the defect is real. The current pattern finds nothing in `a@bücher.de` and only `rg@example.de` in `jörg@example.de`. `findAddresses` has no IPv6 check.
- **Scope:** `findAddresses` has one caller, `verify`. The address kinds are documented only in `docs/areas/web-app.md` and `F1ServerApp/README.md`, plus the script's own comments and decision 0025, and the plan covers all of them.
- **Tier:** `standard` fits, and the module split is justified against the smaller in-place change.

**Objections**
1. `minor`: *Problem / root cause* puts `findAddresses` at "line 658 ff.", but it is at line 589 of `F1ServerApp/demo/export-demo-data.mjs`, and its only call is at line 573. Dev: locate it by name. When moving it, take the constants `emailPattern`, `ipv4Pattern` and `allowedAddresses` and the comment above them, and leave no copy in the script. It is minor because the function name is unambiguous.

**Known limits, no action needed**
- `::ffff:127.0.0.1` (loopback in dual-stack notation) will be reported. That matches the issue, which allows only `::1` and `::`, and the planned documentation wording.
- An address directly after a `\uXXXX` control escape (`\u001ffe80::1`) is missed. This is negligible in this data.
