# Web app

## Scope

The browser application (`F1ServerApp`) that shows the data of the F1 server: its pages, the navigation between
them and how historical sessions, tracks, championships and the server statistics are presented. It also covers the
static demo build, which runs the same app without a server. Users of the web interface rely on it; the server's
endpoints it calls are described in the domain areas.

## Behavior

### Addresses and server connection

- Pages are addressed with hash URLs: the page path follows `#/` (for example `#/sessionsview`), so every page can
  be opened directly on any static web server without rewrite rules.
- The regular builds are served at the root path (`/`); the demo build at `/F1-Telemetry/`.
- The app sends every REST request to `api/...` and connects the hub at `live`, both below one base URL:
  - production build (the Docker image and `npm run build`): the value `apiUrl` that `assets/env.js` sets before the
    app starts; in the Docker image that file is written at container start from `F1SERVER_URL` (see
    [Deployment](deployment.md)), outside it the file holds `http://localhost/`; without a value the app uses
    `https://localhost`;
  - development build (`npm start`, which serves the app at `http://127.0.0.1:4810`): always `http://localhost:4812/`;
  - demo build: the app's own base path, so every request stays relative to `/F1-Telemetry/`.
- At start the app connects to the live hub and starts the server's live session polling (see
  [Live session](live-session.md)).

### Navigation and frame

- Every page shows the navigation bar with the entries *Home*, *Games*, *Tracks*, *Sessions*, *Championships*,
  *Last session*, *Server Statistics* and the live indicator (see [Live session](live-session.md)); the entry of the
  current page is highlighted. On narrow screens the entries collapse behind a toggle button.
- The footer shows `F1 Telemetry © e-networld.com - version: <version>`. The version is the release version in a
  released Docker image and `0.0.0` in every other build.
- Session details, car telemetry, deleting a session and creating a championship open as dialogs on top of the page
  they are started from; they have no address of their own. An address that matches no page opens Home, so the
  old addresses `#/showsession`, `#/deletesession`, `#/cartelemetry` and `#/createchampionship` do too. The session
  details are also available as a page, `#/lastsession?session=<id>`.
- When a request of a page fails, the page shows a short error message (for example `Failed to load sessions.`) for
  5 seconds with a *Dismiss* button; the page keeps what it showed before. Exceptions are named per page below.

### Home (`#/`)

- Shows two status lights. *Status WebAPI* is online when the last request to `api/health` or `api/games`
  succeeded; `api/health` is requested when the page opens and every 30 seconds. *Status Live-Session* is online
  while the connection to the live hub is established.
- Shows the bar chart *Total sessions* with the number of finished sessions per game version, once at least one game
  version exists. It is loaded when the page opens and every 60 seconds.
- Failed requests on this page show no error message; they only turn the WebAPI light off.

### Games (`#/games`)

- Lists every game version the server has received data from, ordered by year, with its name, the game's version
  code and when it was last used. Loaded once when the page opens.

### Sessions (`#/sessionsview`)

- Lists the stored sessions page by page, 15 per page by default; 15, 30 or 50 per page can be chosen, with buttons
  for the first, previous, next and last page. Changing the page or the page size loads that page from the server.
- The *Filter* field narrows the rows of the loaded page, not the stored sessions of other pages: a row stays when
  the trimmed filter text, ignoring case, is contained in its game version, formula, track, session type or fastest
  lap driver. An empty filter shows every row; the filter stays when another page loads, and a row that matches only
  by its driver appears once the driver has arrived.
- Every row shows the game version and formula, the track, the session type, the fastest lap with its driver, the AI
  difficulty and the weather as an icon. The fastest lap is loaded separately per row; a spinner stands in for it
  until it arrives.
- The button next to the fastest lap opens a panel below the row with the sector times of the fastest lap, the
  fastest time of every sector with its driver, the theoretical fastest lap and, when an AI driver set the fastest
  lap, the fastest lap of a human player. Sector times of the fastest lap that are also the session's fastest sector
  are highlighted, and so are sector drivers that are AI. The button's icon shows whether a human or an AI driver
  set the fastest lap and whether that lap holds all three fastest sectors.
- Clicking a row opens the session details dialog (see *Session classification* below).
- A row shows a telemetry button when the session has car telemetry of the player; it opens a dialog with the speed
  (with the gear), throttle and brake of the player's fastest lap, plotted over the lap distance.
- A row shows a championship button when the session can be assigned to a running championship (see
  [Championships and statistics](championships-statistics.md)): *Add to championship* while it is not assigned,
  *Show championship* once it is. Adding assigns the session and switches the button; *Show championship* opens the
  Championships page with that championship selected.
- Hovering a row shows its delete button. Deleting a session asks for its session code (see
  [Sessions](sessions.md)), typed as text of 1–20 digits and sent as typed; the app shows no session code. When the
  server answers `false`, the dialog stays open with the message `The session was not deleted. Check the session code
  and try again.` until the next attempt; after a deletion the list reloads the current page.

### Session classification

- The session details dialog and the Last session page show the session's headline (game version, formula, track,
  session type) and its final classification ordered by finish position.
- The columns depend on the session type:

  | Session type | Columns |
  | ------------ | ------- |
  | Practice, time trial | Position, Driver (car number), Team, Fastest lap time, Laps driven |
  | Qualifying, sprint shootout | Position, Driver (car number), Team, Fastest lap time |
  | Race and sprint | Position, Driver (car number), Team, Grid, Fastest lap time, Pit stops, Laps driven, Total race time |

- The Last session page adds a *Difference* column (gap to the fastest lap) for practice and qualifying sessions.
- The session's fastest lap time is highlighted. Only in race and sprint sessions does the position carry an arrow up or
  down, or an equal sign, comparing it with the grid position; *Total race time* shows the winner's total time and
  the gap to the winner for everybody else.

### Last session (`#/lastsession`)

- Shows the most recently finished session (see [Sessions](sessions.md)) with its AI difficulty and its
  classification as described above. With the query parameter `session` (`#/lastsession?session=<id>`) it shows the
  session with that database id instead.
- Loaded once when the page opens or the query parameter changes.

### Tracks (`#/tracks`)

- Shows one card per track with its name, its number of stored sessions and the fastest laps per game version,
  formula and session kind (practice, qualifying, race) with driver and lap time.
- The card shows the learned outline of the track's most recent game version, drawn with its start/finish line; a
  track without a learned outline shows a stored picture instead (see [Track shapes](track-shapes.md)).
- The switch *Tracks with sessions* is on when the page opens; then only tracks with at least one stored session
  are shown. Switching it off shows every track, and every change of either switch reloads the list; a newer load
  replaces a pending one, and fastest laps are requested only for the tracks shown and outlines only for those the
  list marks as having one.
- The line `<n> Sessions` of a track with sessions is a link to its Track sessions page; a track without sessions
  shows the line as plain text.
- The switch *With reference time* adds the track's reference lap time to the card and the difference to it to every
  fastest lap, with `+` when the lap is slower than the reference and `-` when it is faster; switching it reloads the list.

### Track sessions (`#/tracksessionsview`)

- Opened with the query parameters `trackId` (database id of the track) and `trackName` (shown in the title), it
  lists the stored sessions of that track with game version, track, formula, session type, number of cars and AI
  difficulty. Clicking a row shows or hides its participants with car number, driver, team and nationality.
- Reached from the `<n> Sessions` link of a track card on the Tracks page.
- A *Back* link leads to the Tracks page.

### Championships (`#/championships`)

- A selector lists every championship as `<game version name> - <mode name> - Season <number>`, with the mode names
  *Career*, *My team* and *Solo championship*; for any other mode value the mode name is left out. With the query parameter
  `championshipId` (`#/championships?championshipId=<id>`) that championship is selected when the page opens.
- The selected championship is shown as a table with one row per track: the player's race, qualifying, sprint and
  sprint shootout position, the AI difficulty of the race and the points of race and sprint together. A cell stays empty when its value is `0`. The
  rows follow the calendar of the game version's year by the game track number; a track that is not in the calendar
  follows the calendar tracks in the order the server returned it and is never dropped, and without a calendar that
  order stays. A track that cannot be loaded (not found or another error) is left out of the table. A championship
  without tracks shows an empty table.
- *Create championship* opens a dialog: choose a game version, a mode (*Career*, *My team*, *Solo championship*) and
  the tracks from the calendar of the game version's year, each listed once with its name and game track number
  (Madrid is `42`). Only the ticked tracks of the chosen game version's calendar are sent, in calendar order. Calendars exist for the years 2020 to 2026; for other game
  versions no tracks are offered. The create button is enabled once a game version and a mode are chosen and at
  least 6 tracks are selected. After the championship was created the dialog closes and the list reloads.

### Server Statistics (`#/statistics`)

- Shows the server's packet counters (see [Championships and statistics](championships-statistics.md)): packets
  received in total, in the current and in the last session, the two queues, packets processed and logged, and the
  average processing and logging time per packet in milliseconds with three decimals (only when the count is not 0).
- A *Current session* block shows the game version and, per packet type (all but motion, motion ex, lobby info, time
  trial and unknown), the received packets with their average processing time, plus the unsuccessfully processed
  packets and the errors. A *Last session* block shows the same for the last session once it has received packets.
- The page shows `Waiting...` until the first answer. It requests the statistics again 250 ms after every answer,
  also after a failed request, without an error message.

### Demo build

- `npm run build:demo` builds the demo and `npm run start:demo` serves it at `http://localhost:4810/F1-Telemetry/`.
  No regular build contains demo code.
- Every page shows the banner `Demo: all data comes from a recorded session, the live session is replayed in a loop
  and changes are disabled.`
- The demo has no server. A `GET` request to `api/<path>` is answered with the file `demo-data/api/<path>.json` below
  the base path, with `<path>` in lower case; query parameters play no part. The exceptions:
  - `api/health` answers `200` with `Healthy`, and `api/livesession` answers `200` with an empty body;
  - `api/sessions` takes all sessions from `demo-data/api/sessions.json` and returns the page that `pageIndex` and
    `pageSize` (default 15) select, with `totalCount` the number of all sessions.
- Every other API request (`POST`, `PUT`, `DELETE`, …) fails with `405 Not available in the demo`, so deleting a
  session, creating a championship and adding a session to one show the page's error message.
- The live hub is replaced by a replay of `demo-data/live/recording.json`: a live session is always in progress, and
  the recorded live session data and positions are sent at their recorded times, starting over at the end of the
  recording. A positions frame's time is its session time since the first frame and a session data frame takes the
  time of the positions frame before it, so the replay runs at the speed of the session (see
  [Live session](live-session.md) for the messages).
- The demo data is real server output with every configured name replaced; it is recorded and exported from a
  running server with `F1ServerApp/demo/export-demo-data.mjs` (`npm run demo:record`, `demo:export`, `demo:verify`,
  `demo:retime`, described in `F1ServerApp/README.md`); `demo:verify` fails when the recording's played time and its
  session time differ by more than 2 %, `demo:retime` repairs a recording made with arrival times.
- The script fails instead of writing unchecked or incomplete data:
  - `record`, `export` and `demo:verify` need at least one `--name`; `record` and `export` also run with
    `--no-anonymize` (with a warning), `demo:retime` needs no name.
  - `demo:verify` (and so every command that ends with it) also fails when a file holds an e-mail address (Unicode
    letters included), an IPv4 address other than `127.0.0.1` and `0.0.0.0`, or an IPv6 address not written as `::1`
    or `::`.
  - `export` writes into `demo-data/api.tmp` and replaces `demo-data/api` only after every request succeeded; a
    `404` stops it, except on the two track shape routes, which are skipped for a track without a learned outline.
- The CI job `build-frontend` also runs `npm run build:demo`, so a change that breaks only the demo fails the pull
  request.

## Limits and errors

- Without a reachable server every page stays empty: the Home lights are off, the other pages show their error
  message, and the Statistics page keeps showing `Waiting...` or its last answer.
- In the demo, a request for which no file exists fails like an unreachable server.
- The app has no login; every user who can open it can delete sessions and create championships (see
  [Web API](web-api.md)).

## Related decisions

- [0017 Dialogs have no address of their own](../decisions/0017-dialogs-have-no-address-of-their-own.md)
- [0018 The session filter searches the loaded page](../decisions/0018-session-filter-searches-the-loaded-page.md)
- [0019 The demo recording is timed by the session time](../decisions/0019-the-demo-recording-is-timed-by-the-session-time.md)
- [0020 The demo data script is checked by running it](../decisions/0020-the-demo-data-script-is-checked-by-running-it.md)
- [0025 The demo data script fails instead of writing unchecked or incomplete data](../decisions/0025-the-demo-data-script-fails-closed.md)

## Not here

- The live view, the live indicator and the hub connection: [Live session](live-session.md).
- The data the pages show and the rules behind it: [Sessions](sessions.md), [Track shapes](track-shapes.md),
  [Championships and statistics](championships-statistics.md).
- The Docker image of the web app, `F1SERVER_URL`, `F1SERVER_HOST`, `F1SERVER_PORT` and the nginx proxy:
  [Deployment](deployment.md).
- Serving the app from the server itself and the cross-cutting HTTP rules: [Web API](web-api.md).
- Building and publishing the demo on a release: [`ARCHITECTURE.md`](../ARCHITECTURE.md#cicd--releases).
