import { describe, expect, it, vi } from 'vitest';
import source from '../../public/sw.js?raw';

function worker(network: () => Promise<Response>) {
  const handlers = new Map<string, (event: { request: { method: string; url: string; mode: string }; respondWith: (value: Promise<Response>) => void }) => void>();
  const saved = new Map<string, Response>([['/index.html', new Response('old shell')]]);
  const scope = { location: { origin: 'http://localhost:8088' }, addEventListener: (name: string, handler: typeof handlers extends Map<string, infer F> ? F : never) => handlers.set(name, handler), skipWaiting: vi.fn(), clients: { claim: vi.fn() } };
  const cache = { match: async (key: string) => saved.get(key)?.clone(), open: async () => ({ put: async (key: string, response: Response) => saved.set(key, response) }) };
  // Execute the shipped worker against controlled browser APIs; no live networking.
  new Function('self', 'caches', 'fetch', 'URL', 'Response', source)(scope, cache, network, URL, Response);
  return (path: string, mode = 'navigate') => {
    let response: Promise<Response> | undefined;
    handlers.get('fetch')!({ request: { method: 'GET', url: `http://localhost:8088${path}`, mode }, respondWith: value => { response = value; } });
    return response;
  };
}
describe('deployed application shell', () => {
  it('loads new HTML immediately instead of serving the previous office after deployment', async () => {
    const respond = worker(async () => new Response('new 3D shell'));
    expect(await (await respond('/trading/office')!).text()).toBe('new 3D shell');
  });
  it('keeps an offline shell when navigation networking fails', async () => {
    const respond = worker(async () => { throw new Error('offline'); });
    expect(await (await respond('/trading/office')!).text()).toBe('old shell');
  });
  it('never intercepts authenticated API responses for caching', () => {
    const network = vi.fn(); const respond = worker(network);
    expect(respond('/api/v1/trading/office', 'cors')).toBeUndefined(); expect(network).not.toHaveBeenCalled();
  });
});
