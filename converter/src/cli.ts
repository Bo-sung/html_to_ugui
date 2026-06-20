import type { ConvertOptions } from './pipeline.js';
import type { WaitUntil } from './browser/BrowserRenderer.js';

export interface ParsedArgs {
  command: string;
  options: ConvertOptions;
}

const HELP = `html-to-ugui — convert a rendered web page into a Unity UGUI IR + asset manifest

Usage:
  html-to-ugui convert --input <file|url> --output <dir> --page-name <Name> [options]

Required:
  --input <path|url>       HTML file or URL to render
  --output <dir>           Output folder (e.g. Assets/Generated/LoginPage)
  --page-name <Name>       Page/prefab name

Options:
  --viewport <WxH>         Viewport size (default 1920x1080)
  --dpr <n>                Device pixel ratio (default 1)
  --wait-until <state>     load | domcontentloaded | networkidle | commit (default networkidle)
  --settle-ms <n>          Extra wait after navigation in ms (default 0)
  --base-url <url>         Base URL for resolving relative refs
  --asset-prefix <str>     (reserved) prefix for asset output paths
  --include-assets <bool>  Fetch & convert assets (default true)
  --rasterize-svg <bool>   Rasterize SVG to PNG sprites (default true)
  --convert-fonts <bool>   Collect/convert fonts (default true)
  --fallback-font <name>   Fallback font name recorded for unresolved fonts
  --clean                  Remove the output folder before generating
  --debug                  Emit debug screenshots + reports
  --screenshot             Emit source screenshot only
  -h, --help               Show this help
`;

function parseBool(v: string | undefined, dflt: boolean): boolean {
  if (v === undefined) return dflt;
  return !/^(false|0|no|off)$/i.test(v.trim());
}

function parseViewport(v: string | undefined): { width: number; height: number } {
  if (!v) return { width: 1920, height: 1080 };
  const m = /^(\d+)\s*[x×]\s*(\d+)$/i.exec(v.trim());
  if (!m) throw new Error(`Invalid --viewport "${v}" (expected e.g. 1920x1080)`);
  return { width: parseInt(m[1], 10), height: parseInt(m[2], 10) };
}

export function parseArgs(argv: string[]): ParsedArgs | { help: true } {
  if (argv.length === 0 || argv.includes('-h') || argv.includes('--help')) return { help: true };

  const command = argv[0];
  const flags = new Map<string, string>();
  const bare = new Set<string>();
  for (let i = 1; i < argv.length; i++) {
    const a = argv[i];
    if (a.startsWith('--')) {
      const key = a.slice(2);
      const next = argv[i + 1];
      if (next === undefined || next.startsWith('--')) {
        bare.add(key);
      } else {
        flags.set(key, next);
        i++;
      }
    }
  }

  const req = (key: string): string => {
    const v = flags.get(key);
    if (!v) throw new Error(`Missing required --${key}`);
    return v;
  };

  const options: ConvertOptions = {
    input: req('input'),
    output: req('output'),
    pageName: req('page-name'),
    viewport: parseViewport(flags.get('viewport')),
    dpr: flags.has('dpr') ? parseFloat(flags.get('dpr')!) : 1,
    waitUntil: (flags.get('wait-until') as WaitUntil | undefined) ?? 'networkidle',
    settleMs: flags.has('settle-ms') ? parseInt(flags.get('settle-ms')!, 10) : 0,
    baseUrl: flags.get('base-url'),
    includeAssets: parseBool(flags.get('include-assets'), true),
    rasterizeSvg: parseBool(flags.get('rasterize-svg'), true),
    convertFonts: parseBool(flags.get('convert-fonts'), true),
    fallbackFont: flags.get('fallback-font'),
    clean: bare.has('clean'),
    debug: bare.has('debug'),
    screenshot: bare.has('screenshot'),
  };

  return { command, options };
}

export const helpText = HELP;
