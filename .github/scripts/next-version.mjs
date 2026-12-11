// Works out the next release from the commits since the last one (Conventional Commits).
//
//   release: ...  or  feat!: ... / BREAKING CHANGE  -> major  (3.1.0.0 -> 4.0.0.0)
//   feat: ...                                       -> minor  (3.1.0.0 -> 3.2.0.0)
//   fix: ...  /  perf: ...                          -> patch  (3.1.0.0 -> 3.1.1.0)
//   anything else (docs, chore, refactor, test...)  -> no release
//
// The highest bump wins. When the project file's <Version> is above the last release, that version is released
// as is: it is how a version is forced by hand.
//
// Usage: node next-version.mjs <last released version or ""> <csproj version> <file with commits>
// The commits file holds each commit's full message, separated by a line containing only "---commit---".
// Prints JSON: { "release": bool, "version": "x.y.z.0", "bump": "...", "changelog": "..." }

import { readFileSync } from 'node:fs';
import { pathToFileURL } from 'node:url';

const HEADER = /^(?<type>[a-z]+)(?:\([^)]*\))?(?<breaking>!)?: ?(?<subject>.+)$/i;
const RELEASE_COMMIT = /^(chore\(release\):|Release v\d)/;
const RANK = { none: 0, patch: 1, minor: 2, major: 3 };

export function parseVersion(text) {
    const parts = String(text || '').trim().replace(/^v/, '').split('.').map(Number);
    if (parts.length < 3 || parts.some(n => !Number.isInteger(n) || n < 0)) {
        return null;
    }

    return [parts[0], parts[1], parts[2], parts[3] ?? 0];
}

export function compareVersions(a, b) {
    for (let i = 0; i < 4; i++) {
        if (a[i] !== b[i]) {
            return a[i] - b[i];
        }
    }

    return 0;
}

export function classify(message) {
    const [header = '', ...body] = message.trim().split('\n');
    const match = HEADER.exec(header.trim());
    if (!match) {
        return { bump: 'none', type: null, subject: header.trim() };
    }

    const type = match.groups.type.toLowerCase();
    const breaking = Boolean(match.groups.breaking) || body.some(line => /^BREAKING[ -]CHANGE:/.test(line));
    let bump = 'none';
    if (type === 'release' || breaking) {
        bump = 'major';
    } else if (type === 'feat') {
        bump = 'minor';
    } else if (type === 'fix' || type === 'perf') {
        bump = 'patch';
    }

    return { bump, type, subject: match.groups.subject.trim() };
}

export function applyBump(version, bump) {
    const [major, minor, patch] = version;
    switch (bump) {
        case 'major': return [major + 1, 0, 0, 0];
        case 'minor': return [major, minor + 1, 0, 0];
        case 'patch': return [major, minor, patch + 1, 0];
        default: return version;
    }
}

export function nextRelease(lastReleased, projectVersion, messages) {
    // The workflow's own version commits are not changes.
    const commits = messages
        .filter(m => m.trim() && !RELEASE_COMMIT.test(m.trim()))
        .map(classify);
    const bump = commits.reduce((best, c) => (RANK[c.bump] > RANK[best] ? c.bump : best), 'none');

    const last = parseVersion(lastReleased);
    const project = parseVersion(projectVersion);

    let version = null;
    if (project && (!last || compareVersions(project, last) > 0)) {
        version = project;
    } else if (last && bump !== 'none') {
        version = applyBump(last, bump);
    }

    return {
        release: version !== null,
        version: version ? version.join('.') : null,
        bump: version && project && version === project ? 'forced' : bump,
        changelog: version ? changelog(commits) : ''
    };
}

function changelog(commits) {
    const sections = [
        ['Changements majeurs', c => c.bump === 'major'],
        ['Nouveautés', c => c.type === 'feat' && c.bump !== 'major'],
        ['Corrections', c => (c.type === 'fix' || c.type === 'perf') && c.bump !== 'major']
    ];

    const lines = [];
    for (const [title, keep] of sections) {
        const items = commits.filter(keep).map(c => `- ${c.subject}`);
        if (items.length > 0) {
            lines.push(`${title} :`, ...items, '');
        }
    }

    // A forced version can come without any feat/fix commit: list what went in.
    if (lines.length === 0) {
        lines.push(...commits.map(c => `- ${c.subject}`));
    }

    return lines.join('\n').trim();
}

if (import.meta.url === pathToFileURL(process.argv[1] ?? '').href) {
    const [lastReleased, projectVersion, commitsFile] = process.argv.slice(2);
    const messages = readFileSync(commitsFile, 'utf8').split(/^---commit---$/m);
    process.stdout.write(JSON.stringify(nextRelease(lastReleased, projectVersion, messages)));
}
