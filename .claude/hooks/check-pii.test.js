'use strict';
const { describe, it } = require('node:test');
const assert = require('node:assert/strict');
const { spawnSync } = require('node:child_process');
const { join } = require('node:path');

const HOOK = join(__dirname, 'check-pii.js');
const BLOCKED = 2;
const ALLOWED = 0;

function runHook(content) {
  const input = JSON.stringify({ tool_input: { file_path: 'notes.md', content } });
  return spawnSync(process.execPath, [HOOK], { input, encoding: 'utf8' }).status;
}

describe('check-pii hook', () => {
  it('blocks an email address', () => {
    // Built at runtime so this file holds no literal address.
    const email = ['jordan.lee', 'agency.gov'].join('@');
    assert.equal(runHook(`Contact ${email}`), BLOCKED);
  });

  it('allows npm package@version pins', () => {
    assert.equal(runHook("- next@16.5.2\n- '@next/env@16.5.2'\n- left-pad@1.3.0"), ALLOWED);
  });

  it('allows example domains', () => {
    assert.equal(runHook('Write to someone@example.com'), ALLOWED);
  });
});
