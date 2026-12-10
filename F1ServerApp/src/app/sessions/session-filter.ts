import { SessionViewDataEx } from '../data/sessionviewdataex';

// Checks whether a session matches the filter text of the sessions list (shown fields only)
export function sessionMatchesFilter(session: SessionViewDataEx, filter: string): boolean
{
  const text = filter.trim().toLowerCase();

  if (text.length == 0)
  {
    return true;
  }

  const fields = [session.gameVersion, session.formulaType, session.track, session.sessionType, session.fastestLapDriver];

  return fields.some(field => (field ?? '').toLowerCase().includes(text));
}
