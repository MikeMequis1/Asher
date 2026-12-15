/**
 * Headless smoke test for the Content Patcher JSONL surface (no GUI).
 * Run: node scripts/content-patcher-smoke-test.mjs
 */
import { createIsolatedHostManager } from './smoke-host.js';

let failures = 0;

function fail(message) {
  console.error(`[FAIL] ${message}`);
  failures++;
}

function pass(message) {
  console.error(`[OK] ${message}`);
}

async function main() {
  const host = createIsolatedHostManager();

  try {
    await host.start();
  } catch (err) {
    fail(`host start: ${err.message}`);
    process.exit(1);
  }

  const client = host.client;
  if (!client) {
    fail('no jsonl client');
    process.exit(1);
  }

  try {
    const replacements = await client.request('getContentReplacements');
    if (!Array.isArray(replacements)) {
      fail('getContentReplacements should return an array');
    } else {
      pass(`getContentReplacements (${replacements.length} entries)`);
    }
  } catch (err) {
    fail(`getContentReplacements: ${err.message}`);
  }

  try {
    const result = await client.request('addContentReplacement', {
      target: 'gfx/ui/smoke',
      sourceFilePath: 'missing-smoke-source.png'
    });

    if (result?.success) {
      fail('addContentReplacement should fail for a missing source file');
    } else {
      pass('addContentReplacement failure path');
    }
  } catch (err) {
    fail(`addContentReplacement: ${err.message}`);
  }

  try {
    const result = await client.request('setContentReplacementEnabled', {
      target: 'gfx/ui/smoke',
      enabled: false
    });

    if (result?.success) {
      fail('setContentReplacementEnabled should fail for an unknown target');
    } else {
      pass('setContentReplacementEnabled failure path');
    }
  } catch (err) {
    fail(`setContentReplacementEnabled: ${err.message}`);
  }

  try {
    const result = await client.request('removeContentReplacement', {
      target: 'gfx/ui/smoke'
    });

    if (result?.success) {
      fail('removeContentReplacement should fail for an unknown target');
    } else {
      pass('removeContentReplacement failure path');
    }
  } catch (err) {
    fail(`removeContentReplacement: ${err.message}`);
  }

  await host.stop();
  pass('host shutdown');

  console.error(
    failures === 0 ? '[content-patcher-smoke] all checks passed' : `[content-patcher-smoke] ${failures} failure(s)`
  );
  process.exit(failures === 0 ? 0 : 1);
}

main().catch((err) => {
  console.error(`[content-patcher-smoke] fatal: ${err.message}`);
  process.exit(1);
});
