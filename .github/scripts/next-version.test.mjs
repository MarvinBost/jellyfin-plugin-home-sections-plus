// Run with: node --test .github/scripts/next-version.test.mjs
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { classify, nextRelease } from './next-version.mjs';

test('feat bumps the minor version', () => {
    const r = nextRelease('3.1.0.0', '3.1.0.0', ['feat: nouvelle section']);
    assert.equal(r.version, '3.2.0.0');
    assert.equal(r.bump, 'minor');
});

test('fix and perf bump the patch version', () => {
    assert.equal(nextRelease('3.1.0.0', '3.1.0.0', ['fix: chiffres du Top 10']).version, '3.1.1.0');
    assert.equal(nextRelease('3.1.0.0', '3.1.0.0', ['perf(stats): cache']).version, '3.1.1.0');
});

test('release, a ! or BREAKING CHANGE bump the major version', () => {
    assert.equal(nextRelease('3.1.2.0', '3.1.2.0', ['release: refonte']).version, '4.0.0.0');
    assert.equal(nextRelease('3.1.2.0', '3.1.2.0', ['feat(api)!: nouvelles routes']).version, '4.0.0.0');
    assert.equal(nextRelease('3.1.2.0', '3.1.2.0', ['feat: x\n\nBREAKING CHANGE: y']).version, '4.0.0.0');
});

test('the highest bump wins', () => {
    const r = nextRelease('3.1.0.0', '3.1.0.0', ['fix: a', 'feat: b', 'docs: c']);
    assert.equal(r.version, '3.2.0.0');
    assert.match(r.changelog, /Nouveautés :\n- b/);
    assert.match(r.changelog, /Corrections :\n- a/);
    assert.doesNotMatch(r.changelog, /- c/);
});

test('docs, chore, refactor and free-form messages do not release', () => {
    const r = nextRelease('3.1.0.0', '3.1.0.0', ['docs: readme', 'chore: deps', 'refactor: x', 'Update README']);
    assert.equal(r.release, false);
});

test('a project version above the last release is released as is', () => {
    const r = nextRelease('1.0.2.0', '3.1.0.0', ['Take the plugin version from the build']);
    assert.equal(r.version, '3.1.0.0');
    assert.equal(r.bump, 'forced');
    assert.match(r.changelog, /Take the plugin version/);
});

test('the first release uses the project version', () => {
    assert.equal(nextRelease('', '1.0.0.0', ['feat: init']).version, '1.0.0.0');
});

test('scopes are accepted and the type is case-insensitive', () => {
    assert.equal(classify('Feat(top10): grands chiffres').bump, 'minor');
    assert.equal(classify('fix(seerr): compte').subject, 'compte');
});

test('the version commits made by the workflow are left out', () => {
    const r = nextRelease('3.1.0.0', '3.1.0.0', ['chore(release): v3.1.0.0', 'Release v1.0.2.0: update manifest.json', 'fix: a']);
    assert.equal(r.version, '3.1.1.0');
    assert.equal(r.changelog, 'Corrections :\n- a');
});
