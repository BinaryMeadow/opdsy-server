interface ImportMeta {
  readonly dirname: string;
}

declare const process: {
  env: Record<string, string | undefined>;
  platform: string;
  exitCode: number | undefined;
};

declare module 'node:child_process' {
  interface ChildProcess {
    readonly pid: number | undefined;
    readonly exitCode: number | null;
    kill(signal?: string): boolean;
    once(event: 'exit', listener: (code: number | null) => void): this;
  }
  interface SpawnOptions {
    cwd?: string;
    env?: Record<string, string | undefined>;
    stdio?: 'inherit' | 'ignore' | readonly ('ignore' | 'inherit' | number)[];
  }
  interface SpawnSyncResult {
    status: number | null;
    error?: Error;
  }
  export function spawn(
    command: string,
    args: readonly string[],
    options?: SpawnOptions,
  ): ChildProcess;
  export function spawnSync(
    command: string,
    args: readonly string[],
    options?: SpawnOptions,
  ): SpawnSyncResult;
}

declare module 'node:fs' {
  export function existsSync(path: string): boolean;
  export function mkdirSync(path: string, options?: { recursive?: boolean }): void;
  export function rmSync(path: string, options?: { recursive?: boolean; force?: boolean }): void;
  export function cpSync(source: string, target: string, options?: { recursive?: boolean }): void;
  export function readdirSync(path: string): string[];
  export function readFileSync(path: string, encoding: 'utf8'): string;
  export function writeFileSync(path: string, data: string): void;
  export function openSync(path: string, flags: string): number;
  export function closeSync(fd: number): void;
}

declare module 'node:path' {
  export function join(...parts: string[]): string;
  export function resolve(...parts: string[]): string;
}

declare module 'node:http' {
  interface IncomingMessage {
    readonly url?: string;
    readonly method?: string;
  }
  interface ServerResponse {
    writeHead(status: number, headers?: Record<string, string>): this;
    end(body?: string): this;
  }
  interface Server {
    listen(port: number, host: string, callback: () => void): this;
    address(): { port: number } | string | null;
    close(callback?: () => void): this;
  }
  export function createServer(
    handler: (request: IncomingMessage, response: ServerResponse) => void,
  ): Server;
}
