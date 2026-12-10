import { HttpClient } from '@angular/common/http';

import { SessionViewDataEx } from '../data/sessionviewdataex';
import { sessionMatchesFilter } from './session-filter';

// Session with a distinct text in every shown field, the base URL and the id hold texts no shown field has
function createSession(): SessionViewDataEx
{
  const session = new SessionViewDataEx(undefined as unknown as HttpClient, 'http://base-host/');

  session.sessionId = 4711;
  session.gameVersion = 'Alpha Game';
  session.formulaType = 'Beta Formula';
  session.track = 'Gamma Ring';
  session.sessionType = 'Delta Session';
  session.fastestLapDriver = 'Epsilon Driver';

  return session;
}

describe('sessionMatchesFilter', () =>
{
  // AC2
  it('AC2: matches the shown fields case-insensitively', () =>
  {
    const session = createSession();
    const filters = ['ALPHA', '  beta  ', 'gamma RING', 'DeLtA', 'epsilon driver'];

    const results = filters.map(filter => sessionMatchesFilter(session, filter));

    expect(results).toEqual([true, true, true, true, true]);
  });

  // AC2
  it('AC2: matches every session with an empty filter', () =>
  {
    const session = createSession();

    expect(sessionMatchesFilter(session, ''), 'empty filter').toBe(true);
    expect(sessionMatchesFilter(session, '   '), 'blank filter').toBe(true);
  });

  // AC2
  it('AC2: does not match the base URL or the session id', () =>
  {
    const session = createSession();
    const filters = ['http', 'base-host', '4711', 'zeta'];

    const results = filters.map(filter => sessionMatchesFilter(session, filter));

    expect(results).toEqual([false, false, false, false]);
  });
});
