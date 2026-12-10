# Plan: IPv6 database host is split at its first colon

Source: Issue #733
Tier: standard — the fix changes the parsing logic and control flow of `F1SERVER_DB_HOST` for MariaDB / MySQL and PostgreSQL (more than `patch` allows), creates or changes no security control: it is input handling of an operator-set value.
Security areas touched: Database credentials (`F1SERVER_DB_*` read in `F1Server.Db/Entity/F1ServerDbContext.cs`: how `F1SERVER_DB_HOST` reaches the MySqlConnector and Npgsql connection strings; no credential handling changes)

## Problem / root cause

`F1ServerDbContext.SplitServerAddress` (`F1Server.Db/Entity/F1ServerDbContext.cs:153-173`) takes the first `:` as the
host/port separator (`server.IndexOf(':')`, line 160). An IPv6 address always holds colons, so `::1` becomes host `""`
with the default port (port text `:1` is no number), and `[::1]:5432` becomes host `[` with the default port. Both
callers, `ConfigureMariaDb` (line 316, default 3306) and `ConfigurePostgreSql` (line 438, default 5432), put that host
into the connection string. Brackets are not understood at all.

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
| 6 | Npgsql 11.0.0 reads an unbracketed `::1` in `Host` as an IPv6 literal; MySqlConnector 3.0.0 accepts `Server=::1` and fails only at the connect | Devil's Advocate scratch probe: Npgsql's IPv6 socket constructor fails with `SocketException` 97 (no IPv6 in the session), MySqlConnector `Unable to connect to any of the specified MySQL hosts` | confirmed |
| 7 | Both providers accept a connection on an IPv6 listener for host `::1` | to verify: needs IPv6 loopback, which the session lacks (`TcpListener` on `IPAddress.IPv6Loopback`: `SocketException` 97); the orchestrator names it unverified in the PR's reviewer notes (step 10) | unverified |
| 8 | Npgsql reads `host:port` and comma-separated host lists inside `Host` itself (`Host=127.0.0.1:<p>`, `Port=5432` connected to `<p>`; `Host=db.invalid:5432,127.0.0.1:<p>` moved on to the second host) | Devil's Advocate probe; Security: `[db:7]:5432` passed through would reach port 7 | confirmed |
| 9 | MySqlConnector does not read `host:port` in `Server` (`Server=127.0.0.1:<p>`, `Port=3306` failed, no connection on `<p>`) | Devil's Advocate probe | confirmed |
| 10 | `IPAddress.TryParse` (.NET 11) returns `InterNetworkV6` for `::1`, `fe80::1`, `2001:db8::10`, `::ffff:192.0.2.1`, `fe80::1%eth0`, `[::1]` and `::1:5432`, but also for any zone text: `fe80::1%eth0,127.0.0.1`, `fe80::1%eth0;x=y`, `fe80::1%eth 0`; it returns `false` for `db:5432,other:5433`, `::1,127.0.0.1`, ` ::1` | Lead probe, `dotnet run --file` in the scratchpad | confirmed |
| 11 | Npgsql does not split a `Host` that holds two or more colons and no `]` (`fe80::1%eth0`) into host and port | to verify: the `::1` part is confirmed by fact 6; the Tester, step 6, a scratch `NpgsqlConnection` with `Host=fe80::1%eth0` fails with a socket error, not a name lookup of `fe80`; result logged | unverified |
| 12 | No document other than `README.md:98` and `docs/areas/storage.md:44-47` states the `F1SERVER_DB_HOST` format | grep of `README.md`, `docs/`, `Dockerfile`, `F1ServerApp/docker_entrypoint.sh` | confirmed |

## Acceptance criteria

`SplitServerAddress(server, defaultPort)` with `defaultPort` 3306 and 5432 alike. An *IPv6 literal* is a text that
`IPAddress.TryParse` reads as `AddressFamily.InterNetworkV6` and whose every character is an ASCII letter, a digit, `:`,
`.`, `%`, `-` or `_`.

- AC1: For MariaDB / MySQL and PostgreSQL, `F1SERVER_DB_HOST=[::1]:1` puts host `::1` (no brackets) and port `1` into
  the connection string (`MySqlConnectionStringBuilder.Server` / `NpgsqlConnectionStringBuilder.Host` and `Port`).
- AC2: The forms that already worked keep their result: `db` → (`db`, default), `db:6543` → (`db`, 6543), `db:abc` and
  `db:` → (`db`, default), blank → (`localhost`, default), and `192.0.2.1:5432` → (`192.0.2.1`, 5432).
- AC3: A value that is neither an IPv6 literal nor `[`IPv6 literal`]` followed by nothing or `:` and a port text is
  split at its first colon as today: `[::1`, `[::1]x`, `[::1]5432`, `[::1]]` and `[::1]x,127.0.0.1:5433` → (`[`, default);
  `[db:7]:5432` → (`[db`, default); `db:5432,other:5433` → (`db`, default); `fe80::1%eth0,127.0.0.1` → (`fe80`, default).
- AC4: An IPv6 literal without brackets is returned unchanged as host with the default port: `::1`, `fe80::1`,
  `2001:db8::10`, `::ffff:192.0.2.1`, `fe80::1%eth0`.
- AC5: `[`IPv6 literal`]`, optionally followed by `:` and a port text, returns the literal as host: `[::1]` and `[::1]:` →
  (`::1`, default), `[::1]:5432` → (`::1`, 5432), `[2001:db8::10]:6543` → (`2001:db8::10`, 6543), `[::1]:abc` →
  (`::1`, default), `[fe80::1%eth0]:5432` → (`fe80::1%eth0`, 5432).
- AC6: An empty host part returns `localhost`: `:5432` → (`localhost`, 5432).
- AC7: A port outside 1–65535 returns the default port: `db:0`, `db:65536`, `db:4294967295` → (`db`, default),
  `[::1]:70000` → (`::1`, default). The port text is otherwise read by `uint.TryParse` as today.

## Tests per criterion

| AC | Test(s) | Test file |
| -- | ------- | --------- |
| AC1 | `F1ServerDbContextBuildOptionsPostgreSqlBracketedIpv6HostUsesHostWithoutBrackets`, `F1ServerDbContextBuildOptionsMariaDbBracketedIpv6HostUsesHostWithoutBrackets` | `F1Server.Tests/Repositories/F1ServerDbContextTests.cs` |
| AC2 | `F1ServerDbContextSplitServerAddressReturnsHostAndPort` (existing, category `AC2`; the Tester adds the `192.0.2.1:5432` rows for both default ports in step 6, they pass already) | same |
| AC3 | `F1ServerDbContextSplitServerAddressNoIpv6FormSplitsAtFirstColon` | same |
| AC4 | `F1ServerDbContextSplitServerAddressIpv6WithoutBracketsKeepsValueAsHost` | same |
| AC5 | `F1ServerDbContextSplitServerAddressBracketedIpv6ReturnsHostAndPort` | same |
| AC6 | `F1ServerDbContextSplitServerAddressEmptyHostReturnsLocalhost` | same |
| AC7 | `F1ServerDbContextSplitServerAddressPortOutOfRangeReturnsDefaultPort` | same |

AC3–AC7 are `[DataRow]` tests with every row of their criterion for 3306 and 5432. Every AC3 row is today's result by
design, so the AC3 test cannot fail on the current code: it is deferred to step 6 (mode `coverage`). AC1's tests use
`BuildOptionsWithEnvironment` (`"1"` / `"3"`, `"[::1]:1"`) and assert only the connection string; the MariaDB one wraps
the call in `Assert.ThrowsExactly<DbException>` without asserting the inner exception (the session has no IPv6, fact 6).
The existing tests tagged `AC1` and `AC3` belong to issue #722's plan; they stay unchanged and pass.

## Approach

One rule: recognise the two IPv6 forms; everything else gets today's first-colon split, so no value reaches a host or
port today's code does not reach. Rewrite `SplitServerAddress`, signature unchanged:

1. Blank `server` → (`localhost`, `defaultPort`) — as today.
2. `server` starts with `[`, has a `]`, the text between `[` and the first `]` is an IPv6 literal, and after `]` comes
   nothing or `:` → host = that literal, port text = the text after `]:` (empty otherwise).
3. Otherwise `server` is an IPv6 literal → (`server`, `defaultPort`).
4. Otherwise today's split: no colon → (`server`, `defaultPort`); else host before the first colon, port text after it.
5. A blank host → `localhost` (AC6); the port text → `uint.TryParse` as today, then a value outside 1–65535, or no
   number → `defaultPort` (AC7).

Private helpers: `IsIpv6Literal(string text)` (fact 10: the character check is what keeps `,`, `;` and blanks of a zone
text away from the providers' host lists, fact 8), `TrySplitBracketedAddress(string server, out string host, out string
portText)` for step 2, and `ParsePort(string portText, uint defaultPort)`; each method stays within RH2008 and S3776. A
host from step 4 holds no colon, and an IPv6 literal holds no `,` or `]`, so Npgsql's own split (fact 8) can only see a
comma list in a plain host name — today's behavior (*Out of scope*). The log lines `ConfiguringMariaDb` /
`ConfiguringPostgreSql` print the parsed host as before; MSSQL and the `(int)serverPort` cast stay (AC7 makes it safe).
The XML docs of `SplitServerAddress` name the bracket form.

Early draft PR: no

## Options considered

- **Chosen: recognise valid IPv6 forms, first-colon split for everything else.** A malformed or non-IPv6 value gets
  exactly today's result, so the fix adds no reachable host or port (facts 8, 9).
- **Pass an unbracketed multi-colon or malformed bracket value unchanged** (the first plan) — lost: Npgsql reads host
  lists and `host:port` in `Host` itself (fact 8), so `db:5432,other:5433` and `[db:7]:5432` would reach another host
  or port.
- **Pass such a value unchanged with the default port and document it** — lost for the same reason: documented or not,
  it widens what the setting reaches.
- **Throw a `DbException` on malformed values** — lost: a second error path with its own text, inconsistent with the
  documented fallback for a bad port, for a value the first-colon split already sends to no reachable host.
- **Split at the last colon** — lost: `::1` would become host `:` and port 1; an unbracketed IPv6 address cannot carry a
  port unambiguously (RFC 3986 brackets).
- **Pass the value unchanged and let each provider parse it** — lost: MySqlConnector does not read `host:port` in
  `Server` (fact 9), so MySQL would lose the port.

## Affected projects and types

| Project | Type / file | Change |
| ------- | ----------- | ------ |
| `F1Server.Db` | `Entity/F1ServerDbContext.cs` | `SplitServerAddress` rewritten, private `IsIpv6Literal`, `TrySplitBracketedAddress` and `ParsePort` added |
| `F1Server.Tests` | `Repositories/F1ServerDbContextTests.cs` | tests of *Tests per criterion* |

## Signatures (for the Dev's skeleton)

None: `SplitServerAddress` keeps its signature; the new helpers are private (*Approach*). No skeleton step.

## Test files

`F1Server.Tests/Repositories/F1ServerDbContextTests.cs` (existing).

Existing test code that calls a changed signature: none.

Files of the change no unit test can cover: none.

## Areas

- `docs/areas/storage.md` (+70 words): *Connection settings*, the two `Format of F1SERVER_DB_HOST` bullets for
  MariaDB / MySQL and PostgreSQL state: `host`, `host:port`, an IPv6 address without port (`::1`), an IPv6 address in
  brackets with or without `:port` (`[::1]:5432`); an IPv6 address takes a port only in brackets; a zone id is written
  plainly (`fe80::1%eth0`, not `%25eth0`); a port that is not a number from 1 to 65535 gives the default port; an empty
  host (`:5432`) gives `localhost`; any other value with colons is split at its first colon.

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
- What reaches the providers: a host without colon (today's split) or an IPv6 literal of the character set above, never
  a `host:port`, `]` or a comma the parse added; a value that is no IPv6 form gets today's result (facts 8, 10).
- The host value is logged as before (not a credential); the connection-string builders quote values, so a host cannot
  add connection-string keys.

## Decision records

- none: the fix follows the lenient parse rule already documented in `docs/areas/storage.md` and keeps today's result
  for every non-IPv6 value; the forms are stated there.

## Challenge

1. **Major — "fails closed" is false for PostgreSQL; passed-through multi-colon and malformed values reach Npgsql's own
   host-list and `host:port` parsing.** Accepted, option (a) in a strict form: only an IPv6 literal (TryParse V6 plus a
   character check, because TryParse accepts any zone text, `fe80::1%eth0,127.0.0.1` included — fact 10) is passed
   unbracketed, inside brackets the same check applies, and everything else gets today's first-colon split, the one
   fixed result. Facts 6–11, *Approach*, *Options considered*, *Security considerations* corrected; AC3 has the
   comma-list rows `db:5432,other:5433`, `[::1]x,127.0.0.1:5433`, `fe80::1%eth0,127.0.0.1`.
2. **Minor — no IPv6 loopback in the session.** Accepted: fact 6 records the probe results, the listener-accept part is
   fact 7 (unverified, named in the PR's reviewer notes), both AC1 tests assert the connection string only.
3. **Minor — zone ids.** Accepted: `fe80::1%eth0` in AC4, `[fe80::1%eth0]:5432` in AC5, both default ports;
   `storage.md` states the plain zone form.
4. **Minor — `uint.TryParse` accepts ` 5432` and `+5432`.** Accepted: kept as today, no rows or wording claim otherwise
   (AC7's last sentence).
5. **Minor — MySqlConnector does not parse `host:port`.** Accepted: the option's reason now rests on fact 9.

## Security review

- **Note (fix now) — `[db:7]:5432` sends PostgreSQL to port 7.** Fixed by the rule of Challenge 1 rather than by the
  proposed pass-through: bracket content that is no IPv6 literal leaves the bracket path, and the first-colon split
  gives (`[db`, default) — a host without colon that Npgsql cannot re-split and that fails name resolution, the same
  result as today. Passing `[db:7]:5432` on unchanged would also fail closed (Npgsql splits it to host `[db:7]`), but
  would leave Npgsql's split in the path; one rule for all non-IPv6 values is simpler to test and document. AC3 holds
  the row `[db:7]:5432` → (`[db`, default) for 3306 and 5432.

## Out of scope / follow-ups

- Proposed issue — title: "A comma in F1SERVER_DB_HOST reaches the database client as a host list"; body: "Both
  MySqlConnector (`Server`) and Npgsql (`Host`) read a comma-separated host list, and `F1ServerDbContext.SplitServerAddress`
  passes a host part with commas on unchanged (`db1,db2:5433` → host `db1,db2`). Decide whether a host list is a
  supported setting (document it) or is rejected at startup." Today's behavior, unchanged by #733.
- Leading or trailing whitespace around the value is not trimmed (unchanged behavior).
- Microsoft SQL Server keeps its own data source syntax.
