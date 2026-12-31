# Telemetry ingestion

## Scope

How the service receives telemetry packets — live from an EA F1 game over UDP or recorded from the replay client
over TCP —, which packets it accepts and evaluates for which game version, how it recognizes that a new session
has started, and how it can write every received packet to disk. Players rely on it to have their sessions picked
up, operators on the ports and the raw packet log, and the replay client and every evaluating area (sessions, track
shapes, live session) on the packets it hands on.

## Behavior

### Ports

- The service receives game telemetry on UDP port `20777` and recorded packets on TCP port `20778`. Both ports are
  fixed, cannot be configured and listen on all IPv4 interfaces.
- Packets from both ports go into one shared queue and are processed one at a time in the order they arrived. A
  packet from the replay port is treated exactly like one from the game.
- The game counts as connected from its first UDP packet on and as disconnected after 500 ms without any packet;
  the console then shows `Listening for telemetry data...`.
- While the game is connected or packets are still queued, the console prints packet statistics every 5 minutes
  (packets received in total, in the current and in the last session, average processing time, queue lengths).

### Replay stream

- A replay connection carries any number of packets, each sent as a frame: a 4-byte little-endian signed integer
  with the packet length, followed by exactly that many bytes of the packet as the game sent it.
- A packet length must be between 1 and 4096 bytes. A length of 0 or outside this range ends the connection; the
  packets received before it stay accepted.
- The replay port serves one connection at a time; a further client is accepted once the current one is closed.
  A connection closed by the client, cleanly or not, ends only that connection, never the replay port.

### Packet header

- Every packet starts with the header of the game version that sent it. Its first field, the packet format, is the
  game version (`2019` … `2026`); it also names the packet type (packet id), the unique session id, the session time
  and the frame identifier.
- The header is 23 bytes long for F1 2019, 24 bytes for F1 2020 to 2022 and 29 bytes from F1 2023 on.
- A packet shorter than 23 bytes, or one reporting version 2023 or later that is shorter than 29 bytes, is
  rejected: it is neither evaluated nor logged.

### Supported game versions and packets

F1 2019 to F1 2026 are supported. Which packet ids are read per game version (packet ids as in the game's
specification `docs/F1 20XX Telemetry.md`):

| Id | Packet | Read for game versions |
| -- | ------ | ---------------------- |
| 0 | Motion | 2021–2026 |
| 1 | Session | 2019–2026 |
| 2 | Lap Data | 2019–2026 |
| 3 | Event | 2019–2026 |
| 4 | Participants | 2019–2026 |
| 6 | Car Telemetry | 2019–2026 |
| 7 | Car Status | 2019–2026 |
| 8 | Final Classification | 2020–2026 |
| 11 | Session History | 2021–2026 |
| 14 | Time Trial | 2024–2026 |
| 15 | Lap Positions | 2025–2026 |
| 16 | Car Telemetry 2 | 2026 |

- Car Setups (5), Lobby Info (9), Car Damage (10), Tyre Sets (12) and Motion Ex (13), Motion packets before F1 2021,
  packets with any other id and packets of any other packet format are not evaluated; no error is reported for them.
- Event packets are used only for the session start (`SSTA`), session end (`SEND`) and flashback (`FLBK`) events.
  Car Telemetry 2 and Time Trial packets are read but not evaluated.
- A packet whose packet format is not one of F1 2019 to F1 2026 (for example 2018 or 2027) is ignored before any
  session tracking: it registers no game version, takes no part in the session change detection and changes neither
  the recorded session nor the statistics' session. It is still logged by raw packet logging.
- A read packet must be at least as long as the packet size the game's specification gives for its type and
  version; trailing bytes beyond it are ignored. Two exceptions: Event packets of F1 2022 need only 36 bytes and
  those of F1 2023 and 2024 only 41 bytes, and Lap Data packets have no minimum size — the cars whose data lies
  beyond the end of a short Lap Data packet are read as empty.
- What the other packets contribute is described by the areas that store or show it (*Not here*).

### Evaluation

- Packets are evaluated only when a database is configured ([Storage](storage.md)). Without one, they are still
  received, checked and logged, but nothing is recorded.
- Packets are evaluated only within a recorded session; packets that arrive while no session is recorded serve only
  the session change detection below.

### Session change detection

- The unique session id in the header identifies the session. A received packet with session id `0` is treated as
  part of the session of the previous packet of a supported game version that had a session id other than `0`; with
  no such packet before it, it keeps session id `0`.
- When the session id differs from the one of the previous packet of a supported game version, the new session starts with its first `SSTA`
  event or its first packet of another type than Event and Final Classification: from then on nothing of the
  previous session is evaluated any more.
- Recording of the new session begins with its first Session packet that is recordable. A Session packet is not
  recordable when the session type is Time Trial or unknown, the formula is Supercars or Esports, the session is a
  network (online) game, or the safety car status is formation lap. Until a recordable Session packet arrives, no
  packet of the session is evaluated; every further Session packet is checked again.
- A recordable Session packet whose track number is not in the track list starts no recording: one warning names
  the session code and the track number, and nothing of the session is evaluated until the session id changes.
- A recorded session in which a Participants packet names a car of the multiplayer team (team id `41`) is a network
  game too: recording of it stops with that packet, and the session is removed with its car telemetry, laps, final
  classifications, participants and session attributes. When that removal fails, it stays due: it is tried again with
  each Participants packet of that session and once more when the next session starts
  ([decision 0028](../decisions/0028-a-failed-invalid-session-removal-is-retried.md)). A failed attempt can leave the
  session partly removed; a later attempt completes it. If the last one fails, the server does not try again and what
  is left stays stored.
- From F1 2021 on, the packets that follow the end of a recorded session are held back when a packet other than the
  Final Classification packet ended it. Holding back ends with the Final Classification packet, which is evaluated
  first, or with the first packet of another session, which is evaluated after the held packets; the held packets
  are evaluated in arrival order. A Final Classification packet that ends the session holds nothing back.
- How a recorded session continues and when it counts as finished is described in [Sessions](sessions.md).

### Raw packet logging

- Raw packet logging is available only when the service runs in its container image. There, when
  `F1SERVER_RUN_TELEMETRY_LOGGING` is `true` (exactly, lower case; the image default is `false`) and the directory
  `/var/f1-telemetry` exists at startup, every received packet — from the game and from the replay port — is
  written to disk. At startup the console prints one of these outcomes: `Activating telemetry logging` and
  `Set logging path to <path>` when logging is on; `Logging is not enabled!` in the container with another setting;
  `Telemetry logging not activated: /var/f1-telemetry does not exist!` in the container with the setting `true`
  but without the directory; `Telemetry logging is only available in the container!` outside the container with the
  setting `true` (with another setting, nothing). Outside the container logging stays off.
- Each packet is written unchanged, byte for byte, to its own file
  `/var/f1-telemetry/<version>/<session id>/<type folder>/packet-<session id>-<number>`: `<version>` is the packet
  format (e.g. `2025`), `<session id>` the unique session id in decimal, and `<number>` a running packet number
  counted from service start across all received packets, zero-padded to at least 8 digits. Ordering the files by
  this number restores the order in which the packets were received.
- The type folders are `motion`, `session`, `lapdata`, `event`, `participants`, `car-setups`, `car-telemetry`,
  `car-telemetry-2`, `car-status`, `finalclassification`, `lobby`, `car-damage`, `session-history`, `tyresets`,
  `motionex`, `timetrial` and `lappositions`; a packet with any other id goes to `not-specified`.
- A packet with session id `0` is logged into the folder of the session it was assigned to (see session change
  detection); one without such a session is not logged. Packets of an unsupported packet format are logged under
  their own version folder, without session start lines.
- For every logged packet, one line is appended to `/var/f1-telemetry/<version>/<session id>/received-packets.log`:
  `Timestamp: <yyyy-MM-dd HH:mm:ss.fff> UTC # Number: <number, 10 digits> | Type: <packet type>| Length: <bytes>`,
  with the time the packet was received and the packet type name padded to 20 characters. The directory of the file
  is created when it is missing.
- Before the line of a packet of a supported game version whose (game version, session id) differs from the previous
  logged packet's, a line `Timestamp: <time> UTC # Session starts` padded with `=` is appended: for every session,
  not only the first. When the logged packets alternate between sessions, each switch gets such a line.
- When the session id changes, the `received-packets.log` of the previous session gets a summary between two
  separator lines — packets received in total, errors, and per packet type the number received and the average
  processing time in milliseconds —, followed by a line `Timestamp: <time> UTC # Session finished` padded with `=`.
  Both follow the lines of all packets of that session received before the change, also when logging is behind, and
  the numbers are those counted up to the change.
- Logging runs beside processing and never delays or blocks it.

### Reading packet files

- Started as `F1Server --test <folder>`, the service opens no port and evaluates recorded packet files instead:
  every direct subfolder of `<folder>` (or `<folder>` itself, if it has none) is read in turn, and in it every file
  named `packet-*` at any depth, in the order of the file names. Each file is one packet, as written by the raw
  packet log.
- In this mode, packets are evaluated as described above, except that they are not logged; a file that cannot be
  read or evaluated is reported on the console and the next one follows. The rule for session id `0` (*Session
  change detection*) applies across files, also from a previous subfolder.

## Limits and errors

- If the UDP or the TCP port cannot be opened, the service prints `Error start receiving` with the reason and receives
  nothing. The process then ends with exit code 1, after the configured OpenTelemetry output is flushed: at once in
  the container, elsewhere after a key press.
- A rejected header, a packet shorter than the minimum size of its type and an error while evaluating a packet are
  each reported as a processing error: on the console as `Processing error occurred: <reason>`, in the log and in
  the metrics ([Observability](observability.md)). The reason names the received and the expected minimum length for
  a too short packet. The packet is skipped; processing continues with the next one.
- Ignored packets — of an unsupported type, version or packet id — are not reported as errors.
- A protocol line (packet line, session start or session summary) that cannot be written is logged as an error;
  the packet file and the processing are not affected.
- A broken replay connection is logged as a warning; a framing error closes the connection without a message.
- A packet file that cannot be written is logged as an error; the packet is still processed.
- Packets still queued when the service shuts down are discarded, and with them a session summary still waiting behind
  queued packets.

## Related decisions

- [0006: Raw packet logging runs only in the container](../decisions/0006-raw-packet-logging-only-in-the-container.md)
- [0007: Packets of unsupported game versions are ignored before session tracking](../decisions/0007-packets-of-unsupported-game-versions-are-ignored.md)
- [0008: Time trial sessions stay unrecorded and the time trial processor is removed](../decisions/0008-time-trial-processor-removed.md)
- [0009: Sessions on unknown tracks are not recorded](../decisions/0009-sessions-on-unknown-tracks-are-not-recorded.md)
- [0010: Packets held back after a session end are released by the next session](../decisions/0010-held-back-packets-are-released-by-the-next-session.md)
- [0028: A failed invalid-session removal is retried with the Participants packets](../decisions/0028-a-failed-invalid-session-removal-is-retried.md)

## Not here

- What is stored for a recorded session, when it is finished, and the session endpoints:
  [Sessions](sessions.md).
- Learning track outlines from Motion and Lap Data packets: [Track shapes](track-shapes.md).
- The live push of the current session and the live car positions: [Live session](live-session.md).
- The database variables (`F1SERVER_DATABASE_TYPE`, `F1SERVER_DB_*`) that switch evaluation on:
  [Storage](storage.md).
- Publishing the ports and mounting `/var/f1-telemetry` in Docker: [Deployment](deployment.md).
- Traces, metrics and logs of the packet pipeline: [Observability](observability.md).
- Sending recorded packets to the replay port, renaming and inspecting packet folders:
  [Desktop tools](desktop-tools.md).
