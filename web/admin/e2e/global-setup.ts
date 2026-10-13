import { spawn, spawnSync } from 'node:child_process';
import type { ChildProcess } from 'node:child_process';
import { closeSync, cpSync, existsSync, mkdirSync, openSync, rmSync, writeFileSync } from 'node:fs';
import { createServer } from 'node:http';
import type { Server } from 'node:http';
import { join, resolve } from 'node:path';
import type { E2eEnvironment } from './environment';
import { ADMIN_USER, DISABLED_RELEASE_PATH, RELEASE_PATH } from './environment';

const ROOT = resolve(import.meta.dirname, '../../..');
const WORK = join(ROOT, 'artifacts', 'e2e');
const RUN = join(WORK, 'run');

function pause(milliseconds: number): Promise<void> {
  return new Promise((done) => setTimeout(done, milliseconds));
}

function run(command: string, args: readonly string[]): void {
  const result = spawnSync(command, args, { cwd: ROOT, stdio: 'inherit' });
  if (result.status !== 0) {
    throw new Error(`${command} ${args.join(' ')} failed with ${String(result.status)}.`);
  }
}

function publish(): string {
  const provided = process.env.OPDSY_E2E_PUBLISH;
  if (provided !== undefined && provided !== '') {
    return resolve(provided);
  }
  const output = join(WORK, 'publish');
  run('dotnet', [
    'publish',
    'src/Opdsy.Server.Host',
    '--configuration',
    'Release',
    '--output',
    output,
    '-p:UseAppHost=false',
    '-p:OpdsyBranding=opdsy',
  ]);
  return output;
}

function listen(server: Server): Promise<number> {
  return new Promise((done) => {
    server.listen(0, '127.0.0.1', () => {
      const address = server.address();
      done(typeof address === 'object' && address !== null ? address.port : 0);
    });
  });
}

function close(server: Server): Promise<void> {
  return new Promise((done) => {
    server.close(() => {
      done();
    });
  });
}

async function freePort(): Promise<number> {
  const server = createServer(() => undefined);
  const port = await listen(server);
  await close(server);
  return port;
}

function startFeed(): Server {
  const counts = new Map<string, number>();
  return createServer((request, response) => {
    const path = request.url ?? '/';
    response.writeHead(200, { 'content-type': 'application/json' });
    if (path === '/__requests') {
      response.end(JSON.stringify(Object.fromEntries(counts)));
      return;
    }
    counts.set(path, (counts.get(path) ?? 0) + 1);
    response.end(
      JSON.stringify({
        tag_name: 'v9.9.0',
        html_url: 'https://github.com/BinaryMeadow/opdsy-server/releases/tag/v9.9.0',
        draft: false,
        prerelease: false,
      }),
    );
  });
}

interface ServerSpec {
  name: string;
  books: string;
  feed: string;
  admin?: string;
  updatesEnabled: boolean;
  slowScans?: boolean;
}

function startServer(dll: string, port: number, spec: ServerSpec): ChildProcess {
  const base = join(RUN, spec.name);
  mkdirSync(join(base, 'secrets'), { recursive: true });
  const env: Record<string, string | undefined> = {
    ...process.env,
    ASPNETCORE_ENVIRONMENT: 'Production',
    Opdsy__Port: String(port),
    Opdsy__ConfigDirectory: join(base, 'config'),
    Opdsy__SecretsDirectory: join(base, 'secrets'),
    Opdsy__BooksDirectory: spec.books,
    Opdsy__Scanning__WatcherEnabled: 'false',
    Opdsy__Security__AllowInsecureLocalHttp: 'true',
    Opdsy__Security__AuthenticationPermitsPerMinute: '1000',
    Opdsy__Security__AdminPermitsPerMinute: '20000',
    Opdsy__Security__PagePermitsPerMinute: '20000',
    Opdsy__Updates__Enabled: String(spec.updatesEnabled),
    Opdsy__Updates__FeedUrl: spec.feed,
    Opdsy__Updates__CurrentVersion: '1.0.0',
  };
  if (spec.slowScans === true) {
    env.Opdsy__Scanning__BatchSize = '1';
    env.Opdsy__Scanning__ThrottleDelay = '00:00:00.250';
  }
  if (spec.admin !== undefined) {
    writeFileSync(join(base, 'secrets', 'Opdsy__Setup__AdminPassword'), spec.admin);
    env.Opdsy__Setup__AdminUser = ADMIN_USER;
  }
  const log = openSync(join(RUN, `${spec.name}.log`), 'w');
  const child = spawn('dotnet', [join(dll, 'Opdsy.Server.Host.dll')], {
    cwd: base,
    env,
    stdio: ['ignore', log, log],
  });
  closeSync(log);
  return child;
}

async function waitFor(url: string, child: ChildProcess): Promise<void> {
  for (let attempt = 0; attempt < 240; attempt += 1) {
    if (child.exitCode !== null) {
      throw new Error(`The server for ${url} exited early. See artifacts/e2e/run.`);
    }
    const ok = await fetch(`${url}/api/session`).then(
      (response) => response.ok,
      () => false,
    );
    if (ok) {
      return;
    }
    await pause(250);
  }
  throw new Error(`The server at ${url} did not start.`);
}

class Api {
  private readonly cookies = new Map<string, string>();

  constructor(private readonly url: string) {}

  async send(method: string, path: string, body?: unknown): Promise<Response> {
    const headers: Record<string, string> = { cookie: this.cookieHeader() };
    if (method !== 'GET') {
      const token = (await (await this.send('GET', '/api/antiforgery')).json()) as {
        token: string;
        headerName: string;
      };
      headers[token.headerName] = token.token;
      headers.cookie = this.cookieHeader();
      headers['content-type'] = 'application/json';
    }
    const response = await fetch(`${this.url}${path}`, {
      method,
      headers,
      body: body === undefined ? null : JSON.stringify(body),
    });
    for (const cookie of response.headers.getSetCookie()) {
      const [pair = ''] = cookie.split(';');
      const index = pair.indexOf('=');
      this.cookies.set(pair.slice(0, index), pair.slice(index + 1));
    }
    if (!response.ok) {
      throw new Error(
        `${method} ${path} failed with ${String(response.status)}: ${await response.text()}`,
      );
    }
    return response;
  }

  private cookieHeader(): string {
    return [...this.cookies].map(([name, value]) => `${name}=${value}`).join('; ');
  }
}

function library(
  name: string,
  path: string,
  extra: Record<string, unknown> = {},
): Record<string, unknown> {
  return {
    name,
    path,
    include: [],
    exclude: [],
    mode: 'Filesystem',
    template: null,
    incoming: null,
    rules: [],
    ...extra,
  };
}

interface LibraryState {
  scanning: boolean;
  queued: boolean;
  lastScan: unknown;
}

async function prepareMainServer(url: string, password: string): Promise<void> {
  const api = new Api(url);
  await api.send('POST', '/api/session', { userName: ADMIN_USER, password });
  const existing = (await (await api.send('GET', '/api/admin/libraries')).json()) as {
    id: number;
  }[];
  const first = existing[0]?.id;
  if (first === undefined) {
    await api.send('POST', '/api/admin/libraries', library('Fiction', 'fiction'));
  } else {
    await api.send('PUT', `/api/admin/libraries/${String(first)}`, library('Fiction', 'fiction'));
  }
  await api.send('POST', '/api/admin/libraries', library('Non-fiction', 'non-fiction'));
  await api.send(
    'POST',
    '/api/admin/libraries',
    library('Shelf', 'shelf', {
      mode: 'Managed',
      template: '{author}/{title}',
      incoming: 'incoming',
    }),
  );
  await api.send('POST', '/api/admin/libraries', library('Scratch', 'scratch'));
  await api.send('POST', '/api/admin/scans');
  for (let attempt = 0; attempt < 240; attempt += 1) {
    const response = await api.send('GET', '/api/admin/libraries');
    const libraries = (await response.json()) as LibraryState[];
    if (libraries.every((item) => !item.scanning && !item.queued && item.lastScan !== null)) {
      return;
    }
    await pause(500);
  }
  throw new Error('The e2e libraries were not scanned in time.');
}

function prepareBooks(): { main: string; wizard: string } {
  const main = join(RUN, 'books-main');
  const wizard = join(RUN, 'books-wizard');
  run('dotnet', ['run', 'build/sample-library.cs', '--', main]);
  for (const folder of ['shelf', 'incoming', 'scratch']) {
    mkdirSync(join(main, folder), { recursive: true });
  }
  for (const number of ['50', '51', '52']) {
    cpSync(
      join(main, 'fiction', `fiction-${number}.epub`),
      join(main, 'incoming', `incoming-${number}.epub`),
    );
  }
  for (const number of ['1', '2', '3']) {
    cpSync(
      join(main, 'non-fiction', `field-notes-${number}.epub`),
      join(main, 'scratch', `scratch-${number}.epub`),
    );
  }
  mkdirSync(wizard, { recursive: true });
  for (let copy = 0; copy < 4; copy += 1) {
    cpSync(join(main, 'fiction'), join(wizard, `shelf-${String(copy)}`), { recursive: true });
  }
  return { main, wizard };
}

export default async function globalSetup(): Promise<() => Promise<void>> {
  rmSync(RUN, { recursive: true, force: true });
  mkdirSync(RUN, { recursive: true });
  const dll = publish();
  if (!existsSync(join(dll, 'wwwroot', 'admin', 'index.html'))) {
    throw new Error('The published server has no admin interface. Run npm run build first.');
  }
  const books = prepareBooks();
  const feed = startFeed();
  const feedUrl = `http://127.0.0.1:${String(await listen(feed))}`;
  const password = `e2e-${crypto.randomUUID()}`;
  const mainPort = await freePort();
  const wizardPort = await freePort();
  const main = startServer(dll, mainPort, {
    name: 'main',
    books: books.main,
    feed: `${feedUrl}${RELEASE_PATH}`,
    admin: password,
    updatesEnabled: true,
  });
  const wizard = startServer(dll, wizardPort, {
    name: 'wizard',
    books: books.wizard,
    feed: `${feedUrl}${DISABLED_RELEASE_PATH}`,
    updatesEnabled: false,
    slowScans: true,
  });
  const environment: E2eEnvironment = {
    main: `http://127.0.0.1:${String(mainPort)}`,
    wizard: `http://127.0.0.1:${String(wizardPort)}`,
    feed: feedUrl,
    password,
    books: books.main,
  };
  const teardown = async (): Promise<void> => {
    main.kill();
    wizard.kill();
    await close(feed);
  };
  try {
    await waitFor(environment.main, main);
    await waitFor(environment.wizard, wizard);
    await prepareMainServer(environment.main, password);
  } catch (error) {
    await teardown();
    throw error;
  }
  process.env.OPDSY_E2E = JSON.stringify(environment);
  return teardown;
}
