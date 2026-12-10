import { routes } from './app.module';

// Paths of the dialogs, which only MatDialog.open can provide the data for
const dialogPaths = ['showsession', 'deletesession', 'cartelemetry', 'createchampionship'];

// Paths of the pages that stay
const pagePaths = ['', 'games', 'sessionsview', 'tracks', 'livesession', 'tracksessionsview', 'lastsession', 'statistics', 'championships'];

describe('app routes', () =>
{
  // AC1
  it('AC1: has no route for a dialog', () =>
  {
    const paths = routes.map(route => route.path);

    dialogPaths.forEach(path => expect(paths, 'the dialog ' + path + ' has no address').not.toContain(path));
    pagePaths.forEach(path => expect(paths, 'the page ' + path + ' stays').toContain(path));
  });

  // AC1
  it('AC1: redirects an address without a page to Home', () =>
  {
    const last = routes[routes.length - 1];

    expect(last.path, 'the last route is the wildcard').toBe('**');
    expect(last.redirectTo, 'the wildcard redirects to Home').toBe('');
    expect(routes.filter(route => route.path === '**').length, 'the wildcard exists once').toBe(1);
    expect(routes.length, 'nine pages and the wildcard').toBe(pagePaths.length + 1);
  });
});
