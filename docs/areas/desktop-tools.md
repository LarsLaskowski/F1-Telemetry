# Desktop tools

## Scope

Three programs that run on a developer's or player's computer and work with recorded packet files, the files the
service's raw packet log writes: the replay client sends a recording to the service again, the folder rename tool
gives recorded session folders readable names, and the packet tester searches recordings for particular packet
contents. Developers rely on them to reprocess and inspect sessions without a running game.

## Behavior

### Recorded packet files

- All three tools read recordings in the format of the raw packet log
  ([Telemetry ingestion](telemetry-ingestion.md)): one file per packet, holding the packet's bytes exactly as the
  game sent them, named `packet-<session id>-<number>`, below a folder per session id.
- The replay client and the folder rename tool take the game version of a recording from the packet format field of
  the first file they read.
- The replay client and the packet tester never change, move or delete a packet file; the folder rename tool only
  renames session folders.

### Replay client (F1ReplayClient)

- A Windows desktop application. The target is entered as `<host>:<port>` — the service's replay port, `20778` —
  and can be prefilled with the command-line argument `--host=<host>:<port>`. A replay can be started once the
  target is entered and a folder with packet files is chosen.
- After a folder is chosen, the client collects every file named `packet-*` in it and in all its subfolders and
  replays them in the order of their file names, regardless of the subfolder they are in. It shows the number of
  files, the game version and — when it finds a Session packet in the recording — track, session type, formula,
  total laps, session id and weather.
- The packets are sent over one TCP connection to the replay port, each framed as the replay stream requires
  ([Telemetry ingestion](telemetry-ingestion.md)). The connection stays open for the whole replay; when it breaks,
  it is opened again for the next packet to send.
- By default the packets are sent as fast as possible. Options, each off by default unless stated:
  - *Send data to server* (on by default): when off, the files are read and counted, but nothing is sent.
  - *Ignore car packets*: Car Setups, Car Damage, Tyre Sets, Motion Ex and Lobby Info packets are not sent.
  - *Replay in real time*: packets are sent at the pace of the session time in their headers (below).
  - *Break at* a packet type (Session, Lap Data, Participants, Event, Car Telemetry, Car Telemetry 2, Session
    History, Final Classification, Time Trial, Car Status, Lap Positions, Motion): the replay pauses after sending a
    packet of a selected type until *Continue* is pressed. *Stop* ends the replay.
  - *Sort packets (session time)*, offered for recordings of F1 2023 and later: before the replay, the files are
    ordered by the session time in their header instead of by file name. Only the replay order changes, not the
    files. A file whose header cannot be read sorts as session time 0.
- While replaying, the client shows the number of packets per packet type, the event codes received (newest first,
  without `BUTN`), the elapsed and the estimated total time, and a status line with packets per second, the average
  time per packet for reading, analyzing, connecting and sending, the number of connections (failed, closed by the
  server) and the last error.

### Real-time pacing

- The first packet with a session time sets the start: from then on, each packet is sent once as much wall-clock
  time has passed since the start as session time has passed in the recording. A packet that is already due is
  sent at once.
- Packets without a valid session time (0, negative or not a number, e.g. in the menus) are sent at once and do not
  change the pace.
- The pace starts again at the current packet when the session time goes back by more than 1 s (a flashback or a
  new session), when the next packet is more than 5 s ahead (a gap in the recording is not waited for), after a
  pause (a pause is not made up afterwards) and when real time is switched on again during a replay.

### Folder rename tool (F1SessionFolderRename)

- A console program, started as `F1SessionFolderRename <folder>`. It looks at the direct subfolders of `<folder>`
  whose names consist of digits only — the session id folders of the raw packet log, so `<folder>` is a game
  version folder such as `/var/f1-telemetry/2025`.
- A subfolder that contains `packet-*` files at any depth and in which a Session packet is found is renamed to
  `<track>_<formula>_<session type>`, e.g. `Melbourne_Race` or `Monza_F2_Sprint`:
  - `<track>` is the track name as listed in the game's specification (e.g. `Sakhir (Bahrain)`).
  - `<formula>_` is left out for modern F1 cars; it is `F2_` for F2 and `F1_` for the F1 2026 cars, otherwise the
    formula name.
  - `<session type>` is one of `Practice_1`, `Practice_2`, `Practice_3`, `ShortPractice`, `Qualifying_1`,
    `Qualifying_2`, `Qualifying_3`, `ShortQualifying`, `OneShotQualifying`, `SprintShootout_1`, `SprintShootout_2`,
    `SprintShootout_3`, `ShortSprintShootout`, `OneShotSprintShootout`, `Race`, `Race2`, `Race3`, `TimeTrial` and
    `Sprint`; for any other session type nothing is appended.
  - Characters not allowed in a folder name, `/` and `\` become `_`; leading and trailing dots and spaces are
    removed.
- At the end it prints `Folders renamed: <count>`.

### Packet tester (F1PacketTester)

- A console program, started as `F1PacketTester <folder> <subfolder name>`. It collects every folder named
  `<subfolder name>` directly in `<folder>` or at any depth below it, and reads every file directly in those
  folders (e.g. all `event` or `session` type folders of a raw packet log).
- For each file it prints a line when the file is too small to hold a packet header, when it is an Event packet
  with the code `PENA` (penalty issued), `SPTP` (speed trap triggered) or `FLBK` (flashback), and when it is an
  F1 2024 Session packet with a non-zero number of marshal zones, safety car status or AI difficulty. Other files
  produce no output.

## Limits and errors

- The replay client never sends a file larger than 4096 bytes, the largest packet the replay port accepts.
- A packet that is being sent when the connection breaks is not sent again. After 5 failed connection attempts in a
  row, the replay stops and the status line names the last error.
- A file of a recording that cannot be read is skipped; its error is shown as the last error in the replay client
  and printed by the packet tester.
- A target without a host or without a numeric port after the colon shows an error message when the replay is
  started, and nothing is sent.
- The folder rename tool leaves a folder unchanged when no Session packet is found in it, when a folder of the new
  name already exists, or when the rename fails; a failed rename is printed with the reason.
- Both console programs print a usage or error message and change nothing when the folder argument is missing or
  does not exist; the packet tester prints `No files found` when no folder matches.

## Related decisions

None recorded yet.

## Not here

- How the service accepts replayed packets — the replay port, the frame format and its limits — and how the raw
  packet log names files and folders: [Telemetry ingestion](telemetry-ingestion.md).
- Reading recorded packet files with the service itself (`F1Server --test`):
  [Telemetry ingestion](telemetry-ingestion.md).
- Publishing the replay port and mounting the log volume in Docker: [Deployment](deployment.md).
- The demo recording of the live view the web app replays: [Web app](web-app.md).
