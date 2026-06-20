#!/usr/bin/env node
import { parseArgs, helpText } from './cli.js';
import { convert } from './pipeline.js';

async function main(): Promise<void> {
  const parsed = parseArgs(process.argv.slice(2));
  if ('help' in parsed) {
    process.stdout.write(helpText);
    return;
  }
  if (parsed.command !== 'convert') {
    process.stderr.write(`Unknown command "${parsed.command}". Run with --help.\n`);
    process.exitCode = 1;
    return;
  }
  const result = await convert(parsed.options);
  if (result.warningCount > 0) process.exitCode = 0; // warnings are non-fatal
}

main().catch((err) => {
  process.stderr.write(`\nError: ${err?.message ?? err}\n`);
  process.exitCode = 1;
});
