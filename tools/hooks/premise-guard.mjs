// EN: Permanent control of the Faro premises (AGENTS.md premise 25). One Claude Code hook script, several modes:
//     session-start | prompt | pre-tool | stop. Wired in the USER settings (~/.claude/settings.json) so it covers Faro, dotnet-labs,
//     faro-analytics and any other work on this project. There is no off switch. A malformed payload never blocks (fail open); a rule that fails always does.
// ES: Control permanente de las premisas de Faro (premisa 25 de AGENTS.md). Un script de hook de Claude Code con varios modos:
//     session-start | prompt | pre-tool | stop. Se conecta en la config de USUARIO (~/.claude/settings.json) para cubrir Faro, dotnet-labs,
//     faro-analytics y cualquier trabajo de este proyecto. No hay interruptor para apagarlo. Un payload roto nunca bloquea; una regla que falla siempre bloquea.
import { execFileSync, spawnSync } from 'node:child_process';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';

export const ROOTS = ['d:/faro', 'd:/dotnet-labs', 'd:/faro-analytics'];
export const AUDITOR = 'faro-premise-auditor';
const norm = (p) => String(p ?? '').replace(/\\/g, '/').toLowerCase();
export const inScope = (cwd) => ROOTS.some((r) => norm(cwd) === r || norm(cwd).startsWith(r + '/'));

/** Skills required by what changed (premise 5 and each skill's own scope). / Skills exigidos por lo que cambió. */
export const SKILL_RULES = [
  [/^(src\/faro\.web|web-react)\//, 'faro-front-checks'],
  [/^src\/faro\.[a-z]+\/domain\/|^private\/faro-spec\.txt|^docs\/domain-notes\.md/, 'faro-spec-code-sync'],
  [/^(deploy|terraform|tools\/delivery)\//, 'faro-ops-checks'],
  [/^(src\/faro\.gateway|src\/faro\.appHost|services\/faro-agent)\//i, 'faro-architecture-checks'],
  [/^(services\/faro-analytics|analytics)\//, 'faro-analytics-checks'],
];

function git(cwd, ...args) {
  try {
    return execFileSync('git', args, { cwd, encoding: 'utf8', stdio: ['ignore', 'pipe', 'ignore'] }).trim();
  } catch {
    return '';
  }
}

/** Files changed in the working tree plus the branch against origin/main. / Archivos cambiados en el árbol más la rama contra origin/main. */
export function changedFiles(cwd) {
  const set = new Set();
  for (const l of git(cwd, 'status', '--porcelain', '-uall').split('\n')) if (l.trim()) set.add(l.slice(3).replace(/"/g, '').replace(/.* -> /, ''));
  for (const l of git(cwd, 'diff', '--name-only', 'origin/main...HEAD').split('\n')) if (l.trim()) set.add(l.trim());
  return [...set];
}

/** Reads the session transcript (JSONL) and returns the ordered tool uses. / Lee la transcripción y devuelve los usos de herramientas en orden. */
export function toolUses(transcriptPath) {
  const out = [];
  try {
    for (const line of fs.readFileSync(transcriptPath, 'utf8').split('\n')) {
      if (!line.includes('tool_use')) continue;
      let o;
      try { o = JSON.parse(line); } catch { continue; }
      const c = o?.message?.content;
      if (Array.isArray(c)) for (const b of c) if (b?.type === 'tool_use') out.push({ name: b.name, input: b.input ?? {} });
    }
  } catch { /* no transcript: nothing proven */ }
  return out;
}

const EDITS = new Set(['Edit', 'Write', 'NotebookEdit']);
const isWork = (p) => { const n = norm(p); return n && !n.includes('/.claude/') && !n.includes('/appdata/local/temp/') && !n.includes('faro-tmp-out'); };

export function auditorFresh(uses) {
  let lastEdit = -1, lastAudit = -1;
  uses.forEach((u, i) => {
    if (EDITS.has(u.name) && isWork(u.input.file_path ?? u.input.notebook_path)) lastEdit = i;
    // EN: an agent created in this very session is not registered until restart: a general agent told to follow the auditor file counts.
    // ES: un agente creado en esta misma sesión no se registra hasta reiniciar: cuenta un agente general que sigue el archivo del auditor.
    if ((u.name === 'Agent' || u.name === 'Task') && (u.input.subagent_type === AUDITOR || String(u.input.prompt ?? '').includes(`.claude/agents/${AUDITOR}.md`))) lastAudit = i;
  });
  return lastEdit === -1 || lastAudit > lastEdit; // nothing edited, or audited after the last edit / sin ediciones, o auditado después de la última
}

export function missingSkills(files, uses) {
  const used = new Set(uses.filter((u) => u.name === 'Skill').map((u) => String(u.input.skill ?? '').replace(/^.*:/, '')));
  const need = new Set(['faro-change-flow']);
  for (const f of files) for (const [rx, skill] of SKILL_RULES) if (rx.test(f.toLowerCase())) need.add(skill);
  return [...need].filter((s) => !used.has(s));
}

const SECRET = /-----BEGIN [A-Z ]*PRIVATE KEY-----|\bghp_[A-Za-z0-9]{30,}|\bgithub_pat_[A-Za-z0-9_]{30,}|\bAKIA[0-9A-Z]{16}\b|\bsk-ant-[A-Za-z0-9_-]{20,}/;

/** Static command rules (premises 3, 4, 17, 19 and CLAUDE.md). Returns a reason or ''. / Reglas estáticas de comandos. Devuelve el motivo o ''. */
export function stripQuoted(cmd) {
  // EN: drop heredoc bodies and quoted strings: text that is only written (a commit message, a file) is not a command to run.
  // ES: quita cuerpos de heredoc y textos entre comillas: lo que solo se escribe (un mensaje, un archivo) no es un comando.
  return String(cmd)
    .replace(/<<-?\s*(['"]?)(\w+)\1[^\n]*\n[\s\S]*?\n\s*\2\b/g, ' ')
    .replace(/'[^']*'|"(?:[^"\\]|\\.)*"/g, '""');
}

const CHDIR = 'cd|chdir|pushd|sl|Set-Location|Push-Location';

/**
 * EN: every repository folder a command may act on, conservatively: the folder of a leading `cd <dir>` (else the session folder) plus every other folder named by `cd`, `pushd`, `Set-Location`, `Push-Location`, `sl`, `chdir` or `git -C` anywhere in it (quoted or not, relative ones against the base). A folder that cannot be resolved adds the session folder. Git Bash /d/x becomes D:/x.
 * ES: todas las carpetas de repo sobre las que puede actuar un comando, de forma conservadora: la de un `cd <dir>` inicial (si no, la de la sesión) más toda otra carpeta que nombren `cd`, `pushd`, `Set-Location`, `Push-Location`, `sl`, `chdir` o `git -C` en cualquier parte (con o sin comillas; las relativas contra la base). Una carpeta que no se resuelve suma la de la sesión. /d/x pasa a D:/x.
 */
export function commandRepos(cmd, cwd) {
  const raw = String(cmd).replace(/<<-?\s*(['"]?)(\w+)\1[^\n]*\n[\s\S]*?\n\s*\2\b/g, ' ');
  const unq = (x) => x.replace(/^["']|["']$/g, '');
  const resolve = (base, x) => {
    const drive = /^\/([a-zA-Z])(\/.*)?$/.exec(x);
    const dir = path.resolve(base, drive ? `${drive[1].toUpperCase()}:${drive[2] ?? '/'}` : x);
    return fs.existsSync(dir) ? dir : null;
  };
  const arg = '("[^"]+"|\'[^\']+\'|[^\\s;&|()`]+)';
  const lead = new RegExp(`^\\s*(?:${CHDIR})\\s+${arg}`, 'i').exec(raw);
  const base = (lead && resolve(cwd, unq(lead[1]))) || cwd;
  const dirs = new Set([base]);
  const rest = lead ? raw.slice(lead[0].length) : raw;
  for (const m of rest.matchAll(new RegExp(`(?:\\b(?:${CHDIR})\\s+|\\bgit\\s+-C\\s+)${arg}`, 'gi'))) dirs.add(resolve(base, unq(m[1])) ?? cwd);
  return [...dirs];
}

/** EN: the branch the premise 4 rules see: main if any of the repos is on main or master. / ES: la rama que ven las reglas de la premisa 4: main si alguno de los repos está en main o master. */
export function effectiveBranch(repos, branchOf) {
  const branches = repos.map(branchOf);
  return branches.find((x) => /^(main|master)$/.test(x)) ?? branches[0] ?? '';
}

export function commandViolation(cmd, branch) {
  const c = stripQuoted(cmd).replace(/\s+/g, ' ');
  // EN: a command starts after a separator, optionally behind env, assignments (A=1), command, time or & (PowerShell). / ES: un comando empieza tras un separador, con env, asignaciones, command, time o & opcionales delante.
  const cmdPos = '(^|[;&|(`]|\\$\\()\\s*(?:(?:env|command|time|&)\\s+|\\w+=\\S*\\s+)*';
  const m = (re) => new RegExp(cmdPos + re, 'i').test(c);
  if (/--no-verify|--no-gpg-sign|commit\.gpgsign=false/.test(c)) return 'hooks/signing may not be skipped (Bash guidance, CLAUDE.md) / no se saltean hooks ni firma';
  if (m('git (-C \\S+ )?commit\\b') && /^(main|master)$/.test(branch)) return 'premise 4: nothing straight to main; create a feature/ fix/ bug/ chore/ docs/ branch first / premisa 4: nada directo a main; crear rama';
  const push = m('git (-C \\S+ )?push\\b');
  if (push && (/^(main|master)$/.test(branch) || /HEAD:(main|master)\b|\borigin (main|master)\b/.test(c)) && !/--delete/.test(c)) return 'premise 4: no push to main / premisa 4: no se pushea a main';
  if (m('git (-C \\S+ )?push\\b') && /(--force\b|-f\b)(?!-with)/.test(c)) return 'no force push without Patricio\'s order / sin orden de Patricio no hay force push';
  if (m('(az|azd)\\b') && !m('az bicep\\b')) return 'premise 17: no Azure (only `az bicep` to validate locally) / premisa 17: sin Azure (solo `az bicep` local)';
  if (m('docker (rmi|image rm|image prune|system prune|builder prune)\\b')) return 'premise 19: do not delete images or build cache / premisa 19: no borrar imágenes ni caché';
  return '';
}

/** Mechanical state that must be clean to stop or to commit/PR/merge. Returns reasons. / Estado mecánico que debe estar limpio. */
export function stateViolations(cwd) {
  const v = [];
  const branch = git(cwd, 'branch', '--show-current');
  const files = changedFiles(cwd);
  if (/^(main|master)$/.test(branch) && git(cwd, 'status', '--porcelain', '-uno')) v.push('premise 4: tracked changes on main; move them to a branch / cambios sobre main: pasarlos a una rama');
  for (const f of files) {
    if (!/^docs\/.*\.md$/i.test(f) || /^docs\/archive\//i.test(f) || !fs.existsSync(path.join(cwd, f))) continue;
    const head = fs.readFileSync(path.join(cwd, f), 'utf8').split('\n').slice(0, 15).join('\n');
    if (!/^Status:/m.test(head)) v.push(`premise 6: ${f} has no "Status:" line / ${f} sin línea Status:`);
  }
  const index = fs.existsSync(path.join(cwd, 'docs/INDEX.md')) ? fs.readFileSync(path.join(cwd, 'docs/INDEX.md'), 'utf8') : '';
  for (const l of git(cwd, 'status', '--porcelain', '-uall').split('\n')) {
    const f = l.slice(3);
    if (/^(\?\?|A )/.test(l) && /^docs\/[^/]+\.md$|^docs\/adr\//.test(f) && index && !index.includes(path.basename(f).replace(/\.md$/, ''))) v.push(`premise 6: new doc ${f} is not in docs/INDEX.md / doc nuevo fuera de INDEX.md`);
  }
  const pv = path.join(cwd, 'private');
  if (fs.existsSync(path.join(pv, 'SYNC.md'))) {
    const t = (p) => (fs.existsSync(path.join(pv, p)) ? fs.statSync(path.join(pv, p)).mtimeMs : 0);
    for (const [src, outs] of [['faro-spec.txt', ['faro-spec.pdf', 'artifacts/spec/index.html']], ['roadmap.txt', ['roadmap.pdf', 'artifacts/roadmap/index.html']]]) {
      if (t(src) > t('SYNC.md')) v.push(`premise 7: private/${src} changed after private/SYNC.md; note date and revision in SYNC.md / anotar en SYNC.md`);
      for (const o of outs) if (t(src) > t(o) + 1000) v.push(`premise 7: private/${o} is older than ${src}; run node private/tools/build-docs.mjs and update the artifact / regenerar`);
    }
  }
  return v;
}

function stopCounter(session) {
  // EN: a private folder of the user (not the shared temp dir) and one read-modify-write; losing a count only lets the guard insist once more.
  // ES: una carpeta privada del usuario (no el temporal compartido) y una sola lectura-escritura; perder un conteo solo hace que el guardián insista una vez más.
  const dir = path.join(os.homedir(), '.claude', 'faro-guard');
  fs.mkdirSync(dir, { recursive: true, mode: 0o700 });
  const f = path.join(dir, `${String(session).replace(/\W/g, '')}.n`);
  let n = 0;
  try { n = Number(fs.readFileSync(f, 'utf8')) || 0; } catch { /* first stop of this session */ }
  n += 1;
  fs.writeFileSync(f, String(n), { mode: 0o600 });
  return n;
}

const CHECKLIST = 'Faro premises are MANDATORY (AGENTS.md). Before closing any work: skills for what you touched (faro-change-flow always), agent faro-premise-auditor after the last edit, ask-with-options when in doubt (21), bilingual docs (1), spec back+front (12), flow tests (13), CI/CD only at step end (18), containers down (19). Caveman Spanish, short.';

function out(obj) { process.stdout.write(JSON.stringify(obj)); }

function main(mode, p) {
  const cwd = p.cwd ?? process.cwd();
  if (!inScope(cwd)) return 0;
  if (mode === 'session-start') { out({ hookSpecificOutput: { hookEventName: 'SessionStart', additionalContext: CHECKLIST + ' Read AGENTS.md and docs/INDEX.md first. A permanent guard (tools/hooks/premise-guard.mjs) blocks commit/PR/merge/stop when a premise is unmet.' } }); return 0; }
  if (mode === 'prompt') { out({ hookSpecificOutput: { hookEventName: 'UserPromptSubmit', additionalContext: CHECKLIST } }); return 0; }
  const uses = toolUses(p.transcript_path);
  if (mode === 'pre-tool') {
    const tool = p.tool_name;
    if (tool === 'Write' || tool === 'Edit') {
      const text = `${p.tool_input?.content ?? ''}${p.tool_input?.new_string ?? ''}`;
      if (SECRET.test(text) && !/access\.local\.md$/i.test(String(p.tool_input?.file_path))) return block('premise 3: looks like a secret/token; use CLI login or dotnet user-secrets / premisa 3: parece un secreto');
      return 0;
    }
    const cmd = p.tool_input?.command ?? '';
    // EN: the branch rules see main if any repo the command may touch is on main, so only a leading cd into a repo on a branch relaxes them.
    // ES: las reglas de rama ven main si cualquier repo que el comando puede tocar está en main: solo un cd inicial a un repo en rama las relaja.
    const repos = commandRepos(cmd, cwd);
    const why = commandViolation(cmd, effectiveBranch(repos, (r) => git(r, 'branch', '--show-current')));
    if (why) return block(why);
    const bare = stripQuoted(cmd);
    const gate = /(^|[;&|(`]|\$\()\s*(git (-C \S+ )?commit\b|gh pr (create|merge)\b)/i.test(bare);
    if (!gate) return 0;
    const reasons = repos.flatMap((r) => stateViolations(r));
    if (!auditorFresh(uses)) reasons.push(`premise 25: run the agent ${AUDITOR} after your last edit and fix what it reports before commit/PR/merge / correr el agente ${AUDITOR} después de la última edición`);
    const skills = missingSkills(repos.flatMap((r) => changedFiles(r)), uses);
    if (skills.length) reasons.push(`premise 5: invoke the skill(s) ${skills.join(', ')} for what you changed / invocar la(s) skill(s) ${skills.join(', ')}`);
    if (/gh pr merge/.test(bare)) {
      const num = /gh pr merge\s+(\d+)/.exec(bare)?.[1];
      const r = spawnSync('gh', ['pr', 'checks', ...(num ? [num] : [])], { cwd: repos[0], encoding: 'utf8' });
      if (r.status !== 0) reasons.push(`premise 4: CI is not green yet (gh pr checks exit ${r.status}) / CI todavía no está verde`);
    }
    return reasons.length ? block(reasons.join('\n')) : 0;
  }
  if (mode === 'stop') {
    const reasons = stateViolations(cwd);
    const files = changedFiles(cwd);
    if (files.length && !auditorFresh(uses)) reasons.push(`premise 25: there are changes and ${AUDITOR} has not audited them after the last edit / hay cambios sin auditar por ${AUDITOR}`);
    const names = git(cwd, 'rev-parse', '--show-toplevel') ? spawnSync('docker', ['ps', '--format', '{{.Names}}'], { encoding: 'utf8' }).stdout ?? '' : '';
    const up = names.split('\n').filter((n) => /faro|kind|keycloak|servicebus/i.test(n));
    if (up.length) reasons.push(`premise 19: containers still up (${up.join(', ')}); docker compose down -v / bajar contenedores`);
    if (!reasons.length) return 0;
    if (stopCounter(p.session_id) > 3) { process.stderr.write('GUARD: unmet after 3 tries, letting you stop; tell Patricio what is open / sigue sin cumplirse, avisar a Patricio:\n' + reasons.join('\n') + '\n'); return 0; }
    return block(reasons.join('\n'));
  }
  return 0;
}

function block(msg) {
  process.stderr.write(`BLOCKED by the Faro premise guard / BLOQUEADO por el guardián de premisas:\n${msg}\n`);
  return 2;
}

if (process.argv[1] && path.resolve(process.argv[1]) === path.resolve(import.meta.filename)) {
  let raw = '';
  process.stdin.on('data', (c) => (raw += c));
  process.stdin.on('end', () => {
    let p;
    try { p = JSON.parse(raw || '{}'); } catch { process.exit(0); }
    let code = 0;
    try { code = main(process.argv[2], p); } catch (e) { process.stderr.write(`guard error (not blocking): ${e.message}\n`); }
    process.exit(code);
  });
}
