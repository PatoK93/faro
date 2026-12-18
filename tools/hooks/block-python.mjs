// EN: Claude Code PreToolUse hook (Bash/PowerShell). Blocks launching Python from Claude's tools.
//     Reason: bindflt.sys BSODs coinciding with Python launches (CLAUDE.md, order 2026-12-13).
//     Containers are fine: `docker build` runs Python inside the image, not on this PC.
// ES: Hook PreToolUse de Claude Code (Bash/PowerShell). Bloquea lanzar Python desde las herramientas de Claude.
//     Motivo: BSOD de bindflt.sys al arrancar Python (CLAUDE.md, orden 2026-12-13).
//     Los contenedores no entran: `docker build` corre Python dentro de la imagen, no en esta PC.
let raw = '';
process.stdin.on('data', (c) => (raw += c));
process.stdin.on('end', () => {
  let cmd = '';
  try {
    cmd = JSON.parse(raw)?.tool_input?.command ?? '';
  } catch {
    process.exit(0); // EN: never block on a malformed payload / ES: nunca bloquear por un payload roto
  }
  // EN: python/pip/pipx/py only in command position (start, or after ; & | ( or a backtick/$( ).
  // ES: python/pip/pipx/py solo en posición de comando (inicio, o tras ; & | ( o backtick/$( ).
  const rx = /(^|[;&|(`]|\$\()\s*(&\s*)?(python[\d.]*|pip[\d.]*|pipx|py)(\.exe)?(\s|$)/im;
  if (rx.test(cmd)) {
    process.stderr.write(
      'BLOCKED / BLOQUEADO: Python is not allowed on this PC (CLAUDE.md, 2026-12-13). ' +
        'Use Node, bash or PowerShell, or run it inside Docker. / ' +
        'No se ejecuta Python en esta PC. Usar Node, bash o PowerShell, o Docker.\n',
    );
    process.exit(2);
  }
  process.exit(0);
});
