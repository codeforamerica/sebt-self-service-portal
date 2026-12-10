const { describe, it } = require('node:test');
const assert = require('node:assert/strict');
const requireStateLabel = require('./require-state-label.js');

async function runWithLabels(labelNames) {
  const created = [];
  let failure;
  const github = {
    rest: {
      issues: {
        listComments: async () => ({ data: [] }),
        createComment: async ({ body }) => { created.push(body); },
        updateComment: async () => {},
      },
    },
  };
  const context = {
    repo: { owner: 'o', repo: 'r' },
    payload: { pull_request: { number: 1, labels: labelNames.map((name) => ({ name })) } },
  };
  const core = { setFailed: (message) => { failure = message; } };

  await requireStateLabel({ github, context, core });
  return { created, failure };
}

describe('requireStateLabel', () => {
  it('passes a PR labeled nc', async () => {
    const { created, failure } = await runWithLabels(['nc']);

    assert.equal(failure, undefined);
    assert.equal(created.length, 0);
  });

  it('fails a PR with no state label and lists nc as an option', async () => {
    const { created, failure } = await runWithLabels(['feature']);

    assert.match(failure, /Missing a state label/);
    assert.match(created[0], /`nc` — North Carolina only/);
  });
});
