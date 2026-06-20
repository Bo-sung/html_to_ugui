import { chromium } from 'playwright';
import type { Browser, BrowserContext, Page } from 'playwright';
import { pathToFileURL } from 'node:url';
import { existsSync } from 'node:fs';
import { resolve as resolvePath } from 'node:path';
import { extractSnapshot } from './extract.browser.js';
import type { RawSnapshot } from '../extract/types.js';

export type WaitUntil = 'load' | 'domcontentloaded' | 'networkidle' | 'commit';

export interface RenderOptions {
  /** HTML file path or URL. */
  input: string;
  viewport: { width: number; height: number };
  dpr?: number;
  waitUntil?: WaitUntil;
  /** Extra settle time in ms after navigation (for late JS/animation). */
  settleMs?: number;
  /** Override base URL for resolving relative refs (else derived from input). */
  baseUrl?: string;
  headless?: boolean;
}

/** Resolve a CLI `--input` value to a navigable URL. */
export function inputToUrl(input: string): string {
  if (/^https?:\/\//i.test(input) || input.startsWith('file://')) return input;
  const abs = resolvePath(input);
  if (!existsSync(abs)) {
    throw new Error(`Input file not found: ${abs}`);
  }
  return pathToFileURL(abs).href;
}

/**
 * Owns the headless browser lifecycle. Renders the page (running its JS so
 * React/Vue/Svelte output is present), snapshots the final DOM, and fetches
 * referenced bytes through the page's request context (shares cookies/origin).
 */
export class BrowserRenderer {
  private browser: Browser | null = null;
  private context: BrowserContext | null = null;
  private page: Page | null = null;

  async open(opts: RenderOptions): Promise<void> {
    const url = opts.baseUrl ?? inputToUrl(opts.input);
    this.browser = await chromium.launch({ headless: opts.headless ?? true });
    this.context = await this.browser.newContext({
      viewport: { width: opts.viewport.width, height: opts.viewport.height },
      deviceScaleFactor: opts.dpr ?? 1,
    });
    this.page = await this.context.newPage();
    await this.page.goto(url, { waitUntil: opts.waitUntil ?? 'networkidle' });
    if (opts.settleMs && opts.settleMs > 0) {
      await this.page.waitForTimeout(opts.settleMs);
    }
    // Best-effort: wait for web fonts to finish loading before snapshot.
    await this.page.evaluate(() => (document as any).fonts?.ready).catch(() => undefined);
  }

  async snapshot(): Promise<RawSnapshot> {
    if (!this.page) throw new Error('BrowserRenderer.open() must be called first');
    return this.page.evaluate(extractSnapshot);
  }

  async screenshot(path: string, fullPage = true): Promise<void> {
    if (!this.page) throw new Error('BrowserRenderer.open() must be called first');
    await this.page.screenshot({ path, fullPage });
  }

  /** Fetch resource bytes using the page's request context. Null on failure. */
  async fetch(url: string): Promise<Buffer | null> {
    if (!this.context) throw new Error('BrowserRenderer.open() must be called first');
    if (url.startsWith('data:')) return dataUriToBuffer(url);
    try {
      const res = await this.context.request.get(url, { timeout: 20000 });
      if (!res.ok()) return null;
      return Buffer.from(await res.body());
    } catch {
      return null;
    }
  }

  async close(): Promise<void> {
    await this.page?.close().catch(() => undefined);
    await this.context?.close().catch(() => undefined);
    await this.browser?.close().catch(() => undefined);
    this.page = this.context = this.browser = null;
  }
}

export function dataUriToBuffer(uri: string): Buffer | null {
  const m = /^data:([^;,]*)?(;base64)?,(.*)$/s.exec(uri);
  if (!m) return null;
  const isBase64 = !!m[2];
  const data = m[3];
  try {
    return isBase64 ? Buffer.from(data, 'base64') : Buffer.from(decodeURIComponent(data), 'utf8');
  } catch {
    return null;
  }
}
