// The runtime configuration is loaded by env.js in index.html, the unit tests run without it
(window as unknown as Record<string, unknown>)['env'] = { apiUrl: 'http://localhost/' };
