# F1ServerApp

This project was generated with [Angular CLI](https://github.com/angular/angular-cli). The version
currently pinned in `package.json` is 22.0.8.

## Development server

Run `npm start` for a dev server. Navigate to `http://localhost:4810/`. The application will automatically reload if you change any of the source files.

## Code scaffolding

Run `ng generate component component-name` to generate a new component. You can also use `ng generate directive|pipe|service|class|guard|interface|enum|module`.

## Build

Run `ng build` to build the project. The build artifacts will be stored in the `dist/` directory.

## Demo (GitHub Pages)

The demo is a static build of the web app without a server: `npm run build:demo` (configuration `demo`
in `angular.json`) swaps in a `DemoApiInterceptor` that answers the `api/...` GET requests from the JSON
files in `src/demo-data/api`, and a `DemoSignalrService` that replays the live session recorded in
`src/demo-data/live/recording.json` in an endless loop. Changes (deleting sessions, championships) are
rejected. `npm run start:demo` serves the demo locally at `http://localhost:4810/F1-Telemetry/`.

The demo data is created from a running F1 server with `demo/export-demo-data.mjs`. Every string is
anonymized before it is written, `--name` is repeatable (`"Real Name=Replacement"` sets the replacement).
`record`, `export` and `verify` need at least one `--name`; `record` and `export` also run with
`--no-anonymize`, which writes the data without anonymization (a warning is printed):

1. Start an F1 server with an **empty database** (everything in it ends up in the demo) and the web app
   API at `http://localhost:4812/` (otherwise pass `--server <url>` to every command).
2. Start the recording, it waits for the first live positions:

   ```bash
   npm run demo:record -- --name "Max Kane" --duration 300 --skip 0
   ```

3. Replay the session with the `F1ReplayClient` and the option **Replay in real time**, otherwise the
   packets are sent as fast as possible and the recording gets few frames. The recording stops after
   `--duration` seconds of the session (or with Ctrl+C); `--skip` leaves out the first session seconds
   (e.g. the formation lap).
   Afterwards switch off the real time option, so the rest of the session is processed quickly.
4. When the session is finished, export the API responses:

   ```bash
   npm run demo:export -- --name "Max Kane"
   ```

   The export is written to `src/demo-data/api.tmp` and replaces `src/demo-data/api` only after every request
   succeeded, so the previous export stays when the server is unreachable or a request fails. A `404` answer
   stops the export, except on the track shape routes (`tracks/track/<id>/shape` and
   `tracks/track/<id>/shape/<gameId>`), which are skipped for a track without a learned outline.

5. `npm run demo:verify -- --name "Max Kane"` checks the data again (record and export do this as well):
   none of the names, no e-mail address (Unicode letters included), no IPv4 address other than `127.0.0.1` and
   `0.0.0.0` and no IPv6 address not written as `::1` or `::` may be left in any file, and the recording has to
   play as long as the session time it covers (a difference of more than 2 % fails). Then check the demo with `npm run start:demo` and commit `src/demo-data`. A leftover
   `src/demo-data/api.tmp` of an interrupted export is ignored by Git; delete it before `npm run start:demo`,
   because a local demo build copies it.

`npm run demo:retime` needs no `--name`. It repairs a recording made with arrival times instead of session
times: it drops frames without a session time, sets every frame's time from its session time and runs `verify`
afterwards.

The CI job `build-frontend` builds the demo configuration (`npm run build:demo`) on every pull request. The
workflow `.github/workflows/demo.yml` publishes the demo to GitHub Pages for every release tag
(Settings > Pages > Source: GitHub Actions); without demo data nothing is published.

## Running unit tests

Run `ng test` to execute the unit tests via [Vitest](https://vitest.dev).

## Running end-to-end tests

Run `ng e2e` to execute the end-to-end tests via a platform of your choice. To use this command, you need to first add a package that implements end-to-end testing capabilities.

## Further help

To get more help on the Angular CLI use `ng help` or go check out the [Angular CLI Overview and Command Reference](https://angular.io/cli) page.

## Updating packages

```bash
npm i -g npm-check-updates
ncu -u
npm install
```

## Line endings of docker_entrypoint.sh

`docker_entrypoint.sh` has to keep Unix line endings (`\n`), otherwise the container fails to
start. On Windows the file is easily saved with CRLF, so convert it back before committing:

```bash
sed $'s/\r$//' ./docker_entrypoint.sh > ./docker_entrypoint.unix.sh
```

Run this from a shell that leaves the bytes untouched, for example WSL (Windows key, then `wsl`),
and replace the original with the converted file afterwards.
