// Creates the data of the static demo (GitHub Pages) from a running F1 server.
//
//   record  Records the live session (SignalR) while a session is replayed into the server
//   export  Exports the responses of all API endpoints used by the web app
//   verify  Checks that none of the anonymized names, e-mail addresses and IPv4 addresses is left in the demo data and that the recording is timed by its session time
//   retime  Times an existing recording by its session time
//
// Every string value is anonymized before it is written, so the real names never reach the disk.
// See F1ServerApp/README.md for the complete workflow.

import { mkdir, readdir, readFile, rename, rm, writeFile } from 'node:fs/promises';
import { dirname, join, relative, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { parseArgs } from 'node:util';

import * as signalR from '@microsoft/signalr';

const scriptFolder = dirname(fileURLToPath(import.meta.url));
const defaultOutputFolder = resolve(scriptFolder, '..', 'src', 'demo-data');
const defaultServerUrl = 'http://localhost:4812/';
const defaultReplacement = 'Demo Driver';
const recordingFile = join('live', 'recording.json');
const apiFolder = 'api';
const stagingFolder = 'api.tmp';

// An e-mail address and an IPv4 address (a longer dotted number is no address), checked by verify
const emailPattern = /[\w.+-]+@[\w-]+\.[\w.]+/g;
const ipv4Pattern = /(?<!\d|\d\.)(?:\d{1,3}\.){3}\d{1,3}(?!\.?\d)/g;
const allowedAddresses = ['127.0.0.1', '0.0.0.0'];

// Same maximum as SessionsController.MaxPageSize
const sessionsPageSize = 100;

// Interval of the live positions broadcast of the server in milliseconds
const positionsInterval = 100;

// Maximum relative difference between the played time and the session time of a recording
const spanTolerance = 0.02;

// True for a frame with a session time after the last accepted one, a session time of 0 is a stale snapshot
function isNextFrame(sessionTime, lastSessionTime)
{
  return sessionTime > 0 && (lastSessionTime === null || sessionTime > lastSessionTime);
}

// Time of a frame in milliseconds since the first frame of the recording
function toFrameTime(sessionTime, firstSessionTime)
{
  return Math.round((sessionTime - firstSessionTime) * 1000);
}

// Duration of a recording in milliseconds
function recordingDuration(positions)
{
  return positions[positions.length - 1].time + positionsInterval;
}

const usage = `Usage: node demo/export-demo-data.mjs <record|export|verify|retime> [options]

Options:
  --server <url>        URL of the F1 server API (default: ${defaultServerUrl})
  --name <name>         Name to anonymize, repeatable; "Real Name=Replacement" sets the replacement
                        (default replacement: "${defaultReplacement}", "${defaultReplacement} 2", ...)
                        record, export and verify need at least one --name
  --no-anonymize        record, export: write the data without --name, the names are not anonymized
                        (not for verify)
  --out <folder>        Output folder (default: src/demo-data)
  --duration <seconds>  record: length of the recording in session seconds (default: 300)
  --skip <seconds>      record: session seconds to skip after the first live positions (default: 0)

retime times an existing recording by its session time (uses --out only, needs no --name).`;

// Parses the command line
function readOptions()
{
  const { values, positionals } = parseArgs(
  {
    allowPositionals: true,
    options:
    {
      server: { type: 'string', default: defaultServerUrl },
      name: { type: 'string', multiple: true, default: [] },
      out: { type: 'string', default: defaultOutputFolder },
      duration: { type: 'string', default: '300' },
      skip: { type: 'string', default: '0' },
      'no-anonymize': { type: 'boolean', default: false },
      help: { type: 'boolean', default: false }
    }
  });

  const serverUrl = values.server.endsWith('/') ? values.server : values.server + '/';

  return {
    command: positionals[0],
    help: values.help,
    serverUrl: serverUrl,
    outputFolder: resolve(values.out),
    duration: Number(values.duration) * 1000,
    skip: Number(values.skip) * 1000,
    names: createNameReplacements(values.name),
    anonymize: values['no-anonymize'] === false
  };
}

// Creates the replacements of the names, "Real Name=Replacement" or only "Real Name"
function createNameReplacements(names)
{
  return names.map((entry, index) =>
  {
    const separator = entry.indexOf('=');
    const name = (separator >= 0 ? entry.substring(0, separator) : entry).trim();
    const replacement = separator >= 0 ? entry.substring(separator + 1).trim() : (index === 0 ? defaultReplacement : `${defaultReplacement} ${index + 1}`);

    if (name.length === 0)
    {
      throw new Error(`Invalid --name "${entry}".`);
    }

    return { name: name, replacement: replacement, pattern: new RegExp(escapeRegExp(name), 'gi') };
  });
}

// Requires a name, unless the data may be written without anonymization (record, export)
function requireNames(options, allowUnanonymized)
{
  if (options.names.length > 0)
  {
    return;
  }

  if (allowUnanonymized === false)
  {
    throw new Error('At least one --name is required to verify the demo data.');
  }

  if (options.anonymize)
  {
    throw new Error('At least one --name is required; pass --no-anonymize to write the data without anonymization.');
  }

  console.warn('Warning: no --name given, the names are not anonymized.');
}

function escapeRegExp(value)
{
  return value.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
}

// Replaces the names in all string values of the data
function anonymize(data, names)
{
  if (typeof data === 'string')
  {
    return names.reduce((value, entry) => value.replace(entry.pattern, entry.replacement), data);
  }

  if (Array.isArray(data))
  {
    return data.map(item => anonymize(item, names));
  }

  if (data !== null && typeof data === 'object')
  {
    return Object.fromEntries(Object.entries(data).map(([key, value]) => [key, anonymize(value, names)]));
  }

  return data;
}

// Writes the anonymized data as JSON file
async function writeJson(outputFolder, file, data, names)
{
  const path = join(outputFolder, file);

  await mkdir(dirname(path), { recursive: true });
  await writeFile(path, JSON.stringify(anonymize(data, names)));
}

// Loads an API endpoint, "not found" is no error only for an optional endpoint
async function fetchApi(serverUrl, apiPath, optional = false)
{
  const response = await fetch(serverUrl + 'api/' + apiPath);

  if (optional && response.status === 404)
  {
    return { found: false, data: null };
  }

  if (response.ok === false)
  {
    throw new Error(`GET api/${apiPath} failed: ${response.status} ${response.statusText}`);
  }

  const text = await response.text();

  return { found: true, data: text.length > 0 ? JSON.parse(text) : null };
}

// Path of the demo file of an API path, must match DemoApiInterceptor
function toDemoFile(apiPath, folder = apiFolder)
{
  return join(folder, ...(apiPath.replace(/\/+$/, '').toLowerCase() + '.json').split('/'));
}

// Records the live session of the server
async function record(options)
{
  // Starts the timer of the server that broadcasts the live session data
  await fetch(options.serverUrl + 'api/livesession');

  const connection = new signalR.HubConnectionBuilder().withUrl(options.serverUrl + 'live')
                                                       .withAutomaticReconnect()
                                                       .configureLogging(signalR.LogLevel.Warning)
                                                       .build();

  const cars = new Map();
  const positions = [];
  const sessions = [];
  let session = null;
  let lastSessionTime = null;
  let skipStartSessionTime = null;
  let firstSessionTime = null;
  let lastFrameTime = 0;
  let lastProgress = 0;
  let finish;

  const finished = new Promise(resolveFinished => { finish = resolveFinished; });

  connection.on('livepositionsupdated', livePositions =>
  {
    if (livePositions?.sessionDbId > 0 && livePositions.cars?.length > 0)
    {
      // The recording is bound to the first session with live positions
      if (session === null)
      {
        session = { sessionDbId: livePositions.sessionDbId, trackDbId: livePositions.trackDbId, gameVersionDbId: livePositions.gameVersionDbId };

        console.log(`Live session ${session.sessionDbId} found, skipping ${options.skip / 1000} s and recording ${options.duration / 1000} s...`);
      }

      if (livePositions.sessionDbId !== session.sessionDbId || isNextFrame(livePositions.sessionTime, lastSessionTime) === false)
      {
        return;
      }

      lastSessionTime = livePositions.sessionTime;
      skipStartSessionTime ??= livePositions.sessionTime;

      if (firstSessionTime === null)
      {
        if (livePositions.sessionTime - skipStartSessionTime < options.skip / 1000)
        {
          return;
        }

        firstSessionTime = livePositions.sessionTime;
      }

      lastFrameTime = toFrameTime(livePositions.sessionTime, firstSessionTime);

      livePositions.cars.forEach(car => cars.set(car.arrayIndex, { arrayIndex: car.arrayIndex, driverName: car.driverName, teamName: car.teamName, carNumber: car.carNumber, isPlayer: car.isPlayer }));

      positions.push(
      {
        time: lastFrameTime,
        sessionTime: livePositions.sessionTime,
        frameIdentifier: livePositions.frameIdentifier,
        cars: livePositions.cars.map(car => [car.arrayIndex, car.carPosition, car.driverStatus, round(car.positionX), round(car.positionZ)])
      });

      if (lastFrameTime - lastProgress >= 10000)
      {
        lastProgress = lastFrameTime;

        console.log(`Recorded ${Math.round(lastProgress / 1000)} s (${positions.length} positions, ${sessions.length} session frames)`);
      }

      if (lastFrameTime >= options.duration)
      {
        finish();
      }
    }
  });

  connection.on('livesessiondataupdated', liveSessionData =>
  {
    if (positions.length > 0 && liveSessionData?.dbId === session.sessionDbId)
    {
      sessions.push({ time: lastFrameTime, data: liveSessionData });
    }
  });

  // The live session state is not recorded, the demo creates it from the recording
  connection.on('islivesession', () => {});

  process.once('SIGINT', () =>
  {
    console.log('Recording stopped.');

    finish();
  });

  await connection.start();
  await connection.invoke('SubscribeLivePositions');

  console.log('Connected, waiting for live positions. Start the replay of the session now (with "Replay in real time"), Ctrl+C stops the recording.');

  await finished;
  await connection.stop();

  if (positions.length === 0 || sessions.length === 0)
  {
    throw new Error('Nothing recorded, the server sent no live positions or no live session data.');
  }

  // The live session page needs the session data from the start
  sessions[0].time = 0;

  const recording =
  {
    ...session,
    duration: recordingDuration(positions),
    cars: [...cars.values()].sort((first, second) => first.arrayIndex - second.arrayIndex),
    positions: positions,
    sessions: sessions
  };

  await writeJson(options.outputFolder, recordingFile, recording, options.names);
  await writeJson(options.outputFolder, toDemoFile('livesessiondata'), sessions[0].data, options.names);

  console.log(`Recording of ${Math.round(recording.duration / 1000)} s written to ${join(options.outputFolder, recordingFile)}`);

  await verify(options);
}

// Times an existing recording by its session time
async function retime(options)
{
  const path = join(options.outputFolder, recordingFile);
  const recording = await readJsonIfExists(path);

  if (recording === null)
  {
    throw new Error(`No recording found at ${path}.`);
  }

  const kept = [];
  const oldTimes = [];
  let lastSessionTime = null;

  for (const frame of recording.positions)
  {
    if (isNextFrame(frame.sessionTime, lastSessionTime))
    {
      lastSessionTime = frame.sessionTime;
      kept.push(frame);
      oldTimes.push(frame.time);
    }
  }

  if (kept.length === 0)
  {
    throw new Error('The recording has no positions frame with a session time.');
  }

  const firstSessionTime = kept[0].sessionTime;

  kept.forEach(frame => frame.time = toFrameTime(frame.sessionTime, firstSessionTime));

  // A session data frame takes the new time of the last positions frame that was before it
  let pointer = -1;

  for (const frame of recording.sessions)
  {
    while (pointer + 1 < kept.length && oldTimes[pointer + 1] <= frame.time)
    {
      pointer++;
    }

    frame.time = pointer >= 0 ? kept[pointer].time : 0;
  }

  recording.positions = kept;
  recording.duration = recordingDuration(kept);

  if (recording.sessions.length > 0)
  {
    recording.sessions[0].time = 0;
  }

  await writeJson(options.outputFolder, recordingFile, recording, options.names);

  console.log(`Recording of ${Math.round(recording.duration / 1000)} s written to ${path}`);

  await verify(options);
}

function round(value)
{
  return Math.round(value * 10) / 10;
}

// Exports the responses of all API endpoints used by the web app
async function exportApi(options)
{
  const staging = join(options.outputFolder, stagingFolder);
  let files = 0;
  let sessions = [];
  let tracks = [];

  // The export is written to a staging folder and replaces the api folder only after every request succeeded
  await rm(staging, { recursive: true, force: true });

  try
  {
    // The live session data is written by the recording, it has to survive the export
    const liveSessionData = await readJsonIfExists(join(options.outputFolder, recordingFile));

    if (liveSessionData === null)
    {
      console.warn('Warning: no live recording found, run "record" to fill the live session page.');
    }
    else
    {
      await writeJson(options.outputFolder, toDemoFile('livesessiondata', stagingFolder), liveSessionData.sessions[0].data, options.names);
    }

    const save = async (apiPath, optional = false) =>
    {
      const result = await fetchApi(options.serverUrl, apiPath, optional);

      if (result.found)
      {
        await writeJson(options.outputFolder, toDemoFile(apiPath, stagingFolder), result.data, options.names);

        files++;
      }

      return result.data;
    };

    const games = await save('games') ?? [];

    await save('statistics');
    await save('sessions/lastfinishedsession');
    await save('championship');

    sessions = await loadAllSessions(options.serverUrl);

    await writeJson(options.outputFolder, toDemoFile('sessions', stagingFolder), { items: sessions, totalCount: sessions.length }, options.names);

    files++;

    for (const session of sessions)
    {
      const sessionId = session.sessionDbId;

      console.log(`Session ${sessionId}: ${session.track} (${session.gameVersion})`);

      await save(`sessions/session/${sessionId}`);
      await save(`finalclassification/${sessionId}`);
      await save(`cartelemetry/hasusertelemetry/${sessionId}`);
      await save(`fastestlap/fastestlapdataofsession/${sessionId}`);

      const participants = await save(`participants/participantsofsession/${sessionId}`) ?? [];

      for (const participant of participants.filter(item => item.isHumanControlled))
      {
        await save(`cartelemetry/telemetrybyparticipantfastestlap/${participant.participantDbId}`);
      }

      const championshipId = await save(`championship/isactivechampionship/${sessionId}`);

      if (championshipId > 0)
      {
        await save(`championship/issessioninchampionshipactive/${championshipId}/${sessionId}`);
      }
    }

    tracks = await save('tracks') ?? [];

    for (const track of tracks)
    {
      const trackId = track.trackId;

      await save(`tracks/track/${trackId}`);

      // Optional, not found: the track has no learned outline
      await save(`tracks/track/${trackId}/shape`, true);
      await save(`fastestlap/fastestlap/${trackId}`);
      await save(`sessions/sessionsoftrack/${trackId}`);

      for (const game of games)
      {
        // Optional, not found: the track has no learned outline
        await save(`tracks/track/${trackId}/shape/${game.id}`, true);
      }
    }
  }
  catch (err)
  {
    await rm(staging, { recursive: true, force: true });

    throw err;
  }

  const apiPath = join(options.outputFolder, apiFolder);

  try
  {
    await rm(apiPath, { recursive: true, force: true });
    await rename(staging, apiPath);
  }
  catch (err)
  {
    throw new Error(`Could not replace ${apiPath} with ${staging}: ${err.message}; the new export is in ${stagingFolder}.`);
  }

  console.log(`${files} API responses of ${sessions.length} sessions and ${tracks.length} tracks written to ${apiPath}`);

  await verify(options);
}

// Loads all sessions page by page
async function loadAllSessions(serverUrl)
{
  const sessions = [];

  for (let pageIndex = 0; ; pageIndex++)
  {
    const result = await fetchApi(serverUrl, `sessions?pageIndex=${pageIndex}&pageSize=${sessionsPageSize}`);
    const items = result.data?.items ?? [];

    sessions.push(...items);

    if (items.length === 0 || sessions.length >= (result.data?.totalCount ?? 0))
    {
      return sessions;
    }
  }
}

async function readJsonIfExists(path)
{
  try
  {
    return JSON.parse(await readFile(path, 'utf8'));
  }
  catch (err)
  {
    if (err.code === 'ENOENT')
    {
      return null;
    }

    throw err;
  }
}

// Checks that none of the names, e-mail addresses and IPv4 addresses is left in the demo data
async function verify(options)
{
  const files = await listFiles(options.outputFolder);
  const findings = [];

  for (const file of files)
  {
    const content = await readFile(file, 'utf8');

    options.names.filter(entry => new RegExp(escapeRegExp(entry.name), 'i').test(content))
                 .forEach(entry => findings.push(`${relative(options.outputFolder, file)} contains "${entry.name}"`));

    findAddresses(content).forEach(address => findings.push(`${relative(options.outputFolder, file)} contains the ${address.kind} "${address.value}"`));
  }

  if (findings.length > 0)
  {
    findings.forEach(finding => console.error(finding));

    throw new Error('The demo data is not anonymized.');
  }

  await verifyRecordingTime(options.outputFolder);

  console.log(`${files.length} files checked, none of the ${options.names.length} names and no e-mail or IPv4 address found.`);
}

// Finds the e-mail addresses and the IPv4 addresses of a text, except the local ones
function findAddresses(content)
{
  const emails = [...content.matchAll(emailPattern)].map(match => ({ kind: 'e-mail address', value: match[0] }));

  const addresses = [...content.matchAll(ipv4Pattern)].filter(match => match[0].split('.').every(part => Number(part) <= 255) && allowedAddresses.includes(match[0]) === false)
                                                      .map(match => ({ kind: 'IPv4 address', value: match[0] }));

  return [...emails, ...addresses];
}

// Checks that the recording plays as long as the session it shows
async function verifyRecordingTime(outputFolder)
{
  const recording = await readJsonIfExists(join(outputFolder, recordingFile));

  if (recording === null || recording.positions.length < 2)
  {
    return;
  }

  const first = recording.positions[0];
  const last = recording.positions[recording.positions.length - 1];
  const playedSeconds = (last.time - first.time) / 1000;
  const sessionSeconds = last.sessionTime - first.sessionTime;

  if (Math.abs(playedSeconds - sessionSeconds) > spanTolerance * sessionSeconds)
  {
    throw new Error(`${recordingFile.replace('\\', '/')} plays ${playedSeconds.toFixed(1)} s but covers ${sessionSeconds.toFixed(1)} s of session time; run "npm run demo:retime".`);
  }
}

async function listFiles(folder)
{
  const entries = await readdir(folder, { withFileTypes: true, recursive: true }).catch(() => []);

  return entries.filter(entry => entry.isFile())
                .map(entry => join(entry.parentPath, entry.name));
}

async function main()
{
  const options = readOptions();

  switch (options.help ? undefined : options.command)
  {
    case 'record':
    {
      requireNames(options, true);

      await record(options);

      break;
    }

    case 'export':
    {
      requireNames(options, true);

      await exportApi(options);

      break;
    }

    case 'retime':
    {
      await retime(options);

      break;
    }

    case 'verify':
    {
      requireNames(options, false);

      await verify(options);

      break;
    }

    default:
    {
      console.log(usage);

      process.exitCode = options.help ? 0 : 1;
    }
  }
}

main().catch(err =>
{
  console.error(err.message ?? err);

  process.exitCode = 1;
});
