// EN: Tests of the premise guard (node --test tools/hooks). ES: Pruebas del guardián de premisas.
import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { test } from 'node:test';
import { auditorFresh, commandViolation, inScope, missingSkills } from './premise-guard.mjs';

const guard = path.join(import.meta.dirname, 'premise-guard.mjs');
const run = (mode, payload) => spawnSync('node', [guard, mode], { input: JSON.stringify(payload), encoding: 'utf8' });
const use = (name, input = {}) => ({ name, input });

test('scope: Faro, labs and analytics only', () => {
  assert.ok(inScope('D:\\Faro\\src'));
  assert.ok(inScope('D:\\dotnet-labs\\step-1'));
  assert.ok(!inScope('C:\\Users\\other'));
  assert.ok(!inScope('D:\\FaroX'));
});

test('commands: main, hooks, force, Azure, image deletion are blocked', () => {
  assert.match(commandViolation('git commit -m x', 'main'), /premise 4/);
  assert.equal(commandViolation('git commit -m x', 'feature/a'), '');
  assert.match(commandViolation('git push origin main', 'feature/a'), /premise 4/);
  assert.match(commandViolation('git push', 'main'), /premise 4/);
  assert.equal(commandViolation('git push -u origin feature/a', 'feature/a'), '');
  assert.match(commandViolation('git push --force origin feature/a', 'feature/a'), /force/);
  assert.match(commandViolation('git commit --no-verify -m x', 'feature/a'), /skipped/);
  assert.match(commandViolation('az group create -n x', 'feature/a'), /premise 17/);
  assert.equal(commandViolation('az bicep build --file x.bicep', 'feature/a'), '');
  assert.match(commandViolation('docker system prune -af', 'feature/a'), /premise 19/);
  assert.equal(commandViolation('docker compose down -v', 'feature/a'), '');
});

test('auditor must run after the last edit', () => {
  assert.ok(auditorFresh([]));
  assert.ok(!auditorFresh([use('Edit', { file_path: 'D:/Faro/a.cs' })]));
  assert.ok(auditorFresh([use('Edit', { file_path: 'D:/Faro/a.cs' }), use('Agent', { subagent_type: 'faro-premise-auditor' })]));
  assert.ok(!auditorFresh([use('Agent', { subagent_type: 'faro-premise-auditor' }), use('Write', { file_path: 'D:/Faro/b.md' })]));
  assert.ok(auditorFresh([use('Write', { file_path: 'C:/Users/x/.claude/projects/p/memory/m.md' })])); // memory is not work / la memoria no es trabajo
});

test('skills required by the changed paths', () => {
  const none = missingSkills(['src/Faro.Web/a.ts', 'docs/x.md'], []);
  assert.deepEqual(none.sort(), ['faro-change-flow', 'faro-front-checks']);
  assert.deepEqual(missingSkills(['src/Faro.Web/a.ts'], [use('Skill', { skill: 'faro-front-checks' }), use('Skill', { skill: 'faro-change-flow' })]), []);
});

test('hook: out of scope never blocks; secrets and main are blocked; payload errors fail open', () => {
  assert.equal(run('pre-tool', { cwd: 'C:\\x', tool_name: 'Bash', tool_input: { command: 'git commit -m x' } }).status, 0);
  const secret = run('pre-tool', { cwd: 'D:\\Faro', tool_name: 'Write', tool_input: { file_path: 'D:/Faro/a.txt', content: 'k=ghp_' + 'a'.repeat(36) } });
  assert.equal(secret.status, 2);
  assert.match(secret.stderr, /premise 3/);
  const empty = spawnSync('node', [guard, 'pre-tool'], { input: 'not json', encoding: 'utf8' });
  assert.equal(empty.status, 0);
});

test('hook: session start and prompt inject the checklist', () => {
  const r = run('prompt', { cwd: 'D:\\Faro' });
  assert.equal(r.status, 0);
  assert.match(JSON.parse(r.stdout).hookSpecificOutput.additionalContext, /faro-premise-auditor/);
});

test('hook: commit needs the auditor and the skills (transcript proves it)', () => {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'guard-'));
  const line = (name, input) => JSON.stringify({ message: { content: [{ type: 'tool_use', name, input }] } });
  const tp = path.join(dir, 't.jsonl');
  fs.writeFileSync(tp, line('Edit', { file_path: 'D:/Faro/src/a.cs' }) + '\n');
  const r = run('pre-tool', { cwd: 'D:\\Faro', tool_name: 'Bash', transcript_path: tp, tool_input: { command: 'git commit -m x' } });
  assert.equal(r.status, 2);
  assert.match(r.stderr, /premise 25|premise 4/);
});

test('text that is only written (heredoc, quotes) is not a command', async () => {
  const { stripQuoted } = await import('./premise-guard.mjs');
  assert.doesNotMatch(stripQuoted("cat > f <<'EOF'\n`gh pr merge` and git commit\nEOF"), /gh pr merge/);
  assert.doesNotMatch(stripQuoted('echo "git commit -m x"'), /git commit/);
  assert.match(stripQuoted('git commit -m "msg"'), /git commit/);
});
