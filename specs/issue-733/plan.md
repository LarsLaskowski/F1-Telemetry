# Plan: IPv6 database host is split at its first colon

Source: Issue #733
Tier: standard — the fix changes the parsing logic and control flow of `F1SERVER_DB_HOST` for MariaDB / MySQL and PostgreSQL (more than `patch` allows), creates or changes no security control: it is input handling of an operator-set value.
Security areas touched: Database credentials (`F1SERVER_DB_*` read in `F1Server.Db/Entity/F1ServerDbContext.cs`: how `F1SERVER_DB_HOST` reaches the MySqlConnector and Npgsql connection strings; no credential handling changes)

## Problem / root cause

`F1ServerDbContext.SplitServerAddress` (`F1Server.Db/Entity/F1ServerDbContext.cs:153-173`) takes the first `:` as the
host/port separator (`server.IndexOf(':')`, line 160). An IPv6 address always holds colons, so `::1` becomes host `""`
with the default port (port text `:1` is no number), and `[::1]:5432` becomes host `[` with the default port (port text
`:1]:5432`). Both callers, `ConfigureMariaDb` (line 316, default 3306) and `ConfigurePostgreSql` (line 438, default 5432),
put that host into the connection string. Brackets are not understood at all.

Related defects in the same method, fixed here because the new parse decides them anyway:

- An empty host part (`:5432`) yields host `""` instead of `localhost`, the value blank input already gets (line 157).
- Any `uint` is accepted as port: `db:0` and `db:70000` reach the provider, and a value above `int.MaxValue` is cast to a
  negative `int` for Npgsql (`Port = (int)serverPort`, line 450).

## Verified facts

| # | Claim | Evidence | Status |
| - | ----- | -------- | ------ |
| 1 | `SplitServerAddress` splits at the first colon; `::1` → (`""`, default), `[::1]:5432` → (`[`, default) | `F1ServerDbContext.cs:160-172` read | confirmed |
| 2 | Only MariaDB / MySQL (3306) and PostgreSQL (5432) call it; MSSQL uses the value unchanged as data source | lines 316, 438, 393 | confirmed |
| 3 | `F1Server/Program.cs` only checks that `F1SERVER_DB_HOST` is set, it does not parse it | `Program.cs:168-202` | confirmed |
| 4 | MariaDB sets `ConnectionString` before it connects and throws `DbException` on any connection failure; PostgreSQL logs it and goes on | lines 336-357, 455-470 | confirmed |
| 5 | Existing test rows (`db`, `db:6543`, `db:abc`, `db:`, blank) for both default ports keep their results under the new rules | `F1ServerDbContextTests.cs:83-92` against *Approach* | confirmed |
| 6 | MySqlConnector (via Microting.EntityFrameworkCore.MySql 11.0.0) and Npgsql (11.0.0) connect to an IPv6 literal given unbracketed as `Server` / `Host` with the port in `Port` | to verify: the Tester, step 6, a scratch check (not committed) that opens `MySqlConnection` and `NpgsqlConnection` with host `::1` against a `TcpListener` on `IPAddress.IPv6Loopback` and sees the listener accept; result logged. Where the session has no IPv6 loopback it stays unverified and is named in the PR's reviewer notes. The design fails closed either way: a host the provider rejects fails the connection, it never reaches another host | unverified |
| 7 | No document other than `README.md:98` and `docs/areas/storage.md:44-47` states the `F1SERVER_DB_HOST` format | grep of `README.md`, `docs/`, `Dockerfile`, `F1ServerApp/docker_entrypoint.sh` for `F1SERVER_DB_HOST` / `host:port` | confirmed |
| 8 | Npgsql rejects a negative `Port` | to verify: not needed, the range check of AC7 keeps such values from the builder (no owner) | unverified |

## Acceptance criteria

`SplitServerAddress(server, defaultPort)` with `defaultPort` 3306 and 5432 alike:

- AC1: For MariaDB / MySQL and PostgreSQL, `F1SERVER_DB_HOST=[::1]:1` puts host `::1` (no brackets) and port `1` into
  the connection string (`MySqlConnectionStringBuilder.Server` / `NpgsqlConnectionStringBuilder.Host` and `Port`).
- AC2: The forms that already worked keep their result: `db` → (`db`, default), `db:6543` → (`db`, 6543), `db:abc` and
  `db:` → (`db`, default), blank → (`localhost`, default), and `192.0.2.1:5432` → (`192.0.2.1`, 5432).
- AC3: A value that starts with `[` but has no `]`, or has anything other than nothing or `:` right after the first `]`
  (`[::1`, `[::1]x`, `[::1]5432`, `[::1]]`), is returned unchanged as host with the default port.
- AC4: A value without brackets that holds two or more colons (`::1`, `fe80::1`, `2001:db8::10`, `::ffff:192.0.2.1`) is
  returned unchanged as host with the default port.
- AC5: A bracketed value returns the text between the brackets as host: `[::1]` and `[::1]:` → (`::1`, default),
  `[::1]:5432` → (`::1`, 5432), `[2001:db8::10]:6543` → (`2001:db8::10`, 6543), `[::1]:abc` → (`::1`, default).
- AC6: An empty or blank host part returns `localhost`: `:5432` → (`localhost`, 5432), `[]:5432` → (`localhost`, 5432),
  `[ ]` → (`localhost`, default).
- AC7: A port outside 1–65535 returns the default port: `db:0`, `db:65536`, `db:4294967295`, `[::1]:70000` → host as
  parsed, default port.

## Tests per criterion

| AC | Test(s) | Test file |
| -- | ------- | --------- |
| AC1 | `F1ServerDbContextBuildOptionsPostgreSqlBracketedIpv6HostUsesHostWithoutBrackets`, `F1ServerDbContextBuildOptionsMariaDbBracketedIpv6HostUsesHostWithoutBrackets` | `F1Server.Tests/Repositories/F1ServerDbContextTests.cs` |
| AC2 | `F1ServerDbContextSplitServerAddressReturnsHostAndPort` (existing, category `AC2`; the Tester adds the `192.0.2.1:5432` rows for both default ports in step 6, they pass already) | same |
| AC3 | `F1ServerDbContextSplitServerAddressMalformedBracketsKeepsValueAsHost` | same |
| AC4 | `F1ServerDbContextSplitServerAddressIpv6WithoutBracketsKeepsValueAsHost` | same |
| AC5 | `F1ServerDbContextSplitServerAddressBracketedIpv6ReturnsHostAndPort` | same |
| AC6 | `F1ServerDbContextSplitServerAddressEmptyHostReturnsLocalhost` | same |
| AC7 | `F1ServerDbContextSplitServerAddressPortOutOfRangeReturnsDefaultPort` | same |

AC3–AC7 are `[DataRow]` tests with rows for 3306 and 5432 each. AC1's tests use `BuildOptionsWithEnvironment` (`"1"` /
`"3"`, `"[::1]:1"`); the MariaDB one wraps it in `Assert.ThrowsExactly<DbException>` (port 1 refuses, as in the
existing `F1ServerDbContextBuildOptionsMariaDbUnreachableThrowsDbException`) and asserts only the connection string, not
the inner exception type (a session without IPv6 fails differently). The existing tests tagged `AC1` and `AC3` belong to
issue #722's plan; they stay unchanged and pass.

## Approach

Rewrite `SplitServerAddress`, signature unchanged, in this order:

1. Blank `server` → (`localhost`, `defaultPort`) — as today.
2. `server` starts with `[` → private helper `SplitBracketedAddress(string server, uint defaultPort)`: the index of the
   first `]`; none, or a character after it other than `:` → (`server`, `defaultPort`) unchanged (AC3); otherwise host
   = text between the brackets, port text = text after `]:` (empty when the value ends at `]` or `]:`).
3. Otherwise: no colon → (`server`, `defaultPort`); more than one colon (`IndexOf(':') != LastIndexOf(':')`) →
   (`server`, `defaultPort`) (AC4); exactly one → host before it, port text after it.
4. A blank host → `localhost` (AC6); port from private helper `ParsePort(string portText, uint defaultPort)`:
   `uint.TryParse` as today, then a value outside 1–65535 → `defaultPort` (AC7).

Brackets are stripped, so both providers get the plain IPv6 literal (fact 6). The callers, the log line
`ConfiguringMariaDb` / `ConfiguringPostgreSql` (which now print `::1` instead of `[`) and MSSQL are unchanged. The
`(int)serverPort` cast at line 450 stays; AC7 makes it safe. Each method stays within RH2008 and S3776 (the reason for
the two helpers); the XML docs of `SplitServerAddress` name the bracket form.

Early draft PR: no

## Options considered

- **Chosen: bracket-aware split, malformed values passed on unchanged.** Matches the lenient rule #722 documented (a
  port that is no number → default port); a malformed host then fails at the connection like any wrong host name
  (MariaDB ends the service with `DbException`, PostgreSQL fails its migration), so no other host is reached.
- **Throw a `DbException` on malformed values** — lost: a second error path with its own text, inconsistent with the
  documented fallback for a bad port, for a failure the connection reports anyway.
- **Split at the last colon** — lost: `::1` would become host `:` and port 1, `fe80::1` host `fe80:` and port 1;
  an unbracketed IPv6 address cannot carry a port unambiguously (RFC 3986 brackets).
- **`IPEndPoint.TryParse` for IP literals, the current split otherwise** — lost: `IPEndPoint.TryParse("::1:5432")`
  reads an IPv6 address without port, the same as rule 3 but through a library whose zone-id and port-range rules the
  area document would have to restate; two parsers for one setting.
- **Pass the value unchanged and let each provider parse it** — lost: the per-provider default port and the
  documented `host:port` form would depend on whether MySqlConnector parses `host:port` at all (unverified), and the
  log line would no longer name the host.

## Affected projects and types

| Project | Type / file | Change |
| ------- | ----------- | ------ |
| `F1Server.Db` | `Entity/F1ServerDbContext.cs` | `SplitServerAddress` rewritten, private `SplitBracketedAddress` and `ParsePort` added |
| `F1Server.Tests` | `Repositories/F1ServerDbContextTests.cs` | tests of *Tests per criterion* |

## Signatures (for the Dev's skeleton)

None: `SplitServerAddress` keeps its signature; the two new helpers are private (*Approach*). No skeleton step.

## Test files

`F1Server.Tests/Repositories/F1ServerDbContextTests.cs` (existing).

Existing test code that calls a changed signature: none.

Files of the change no unit test can cover: none.

## Areas

- `docs/areas/storage.md` (+60 words): *Connection settings*, the two `Format of F1SERVER_DB_HOST` bullets for
  MariaDB / MySQL and PostgreSQL state the forms of AC2–AC7: `host`, `host:port`, an IPv6 address without port, an IPv6
  address in brackets with or without `:port`; a port only in brackets for IPv6; a port that is not a number from 1 to
  65535 gives the default port; an empty host gives `localhost`; a malformed bracket value is used unchanged as host.

## Documentation updates

- `docs/areas/storage.md` — as *Areas* (Dev, step 6).
- `README.md:98` — the `F1SERVER_DB_HOST` row names the IPv6 forms (`::1`, `[::1]:5432`) beside `host` / `host:port`
  and links *Storage* for the details (Dev).
- No changelog file exists; the PR carries its release-notes label (orchestrator, step 10). `docs/ARCHITECTURE.md`:
  no statement of the host format (sweep: none).

## Architecture check

Multi-database support is kept: both providers that split the host share the one helper; MSSQL is untouched. No
guarantee of `.squad/project.md` changes; the start-up failure rule of record 0001 holds unchanged.

## Security considerations

- [x] No limits on parsed input beyond the port range 1–65535 (applies to the parsed number).
- [x] Exceptions reaching a user-visible message: none new; a malformed or unreachable host ends in the existing
  `DbException` (`The MariaDB / MySQL server version could not be read`) or the PostgreSQL connection error, as today.
- The host value is logged as before (not a credential); the connection-string builders quote values, so a host
  cannot add connection-string keys.

## Decision records

- none: the fix follows the lenient parse rule already documented in `docs/areas/storage.md`; the forms are stated
  there.

## Out of scope / follow-ups

- Leading or trailing whitespace around the value is not trimmed (unchanged behavior).
- Microsoft SQL Server keeps its own data source syntax.
