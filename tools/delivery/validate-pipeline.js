// Validates Azure Pipelines YAML files against Microsoft's published schema (UC-106, NFR-48). Never runs the pipeline.
// Valida los YAML de Azure Pipelines contra el esquema publicado por Microsoft. No corre el pipeline.
// Usage / Uso: NODE_PATH=<dir with ajv@8 and yaml> node tools/delivery/validate-pipeline.js <schema.json> <file.yml>...
//
// Two known limits of Microsoft's schema (a false positive otherwise) are handled on purpose:
// 1. Compile-time blocks `${{ if ... }}:` are not part of the schema: they are inlined as if the condition were true, so what is inside is still checked.
// 2. A parameter `default` of type boolean is rejected by the schema (it lists string, array, object) although Azure accepts it: it is checked as text.
// Dos límites conocidos del esquema de Microsoft (falsos positivos) se tratan a propósito:
// 1. Los bloques `${{ if ... }}:` de compilación no están en el esquema: se expanden como si la condición fuera verdadera, así lo de adentro se valida.
// 2. El `default` booleano de un parámetro lo rechaza el esquema aunque Azure lo acepta: se valida como texto.
'use strict';
const fs = require('fs');
const Ajv = require('ajv');
const YAML = require('yaml');

const [schemaPath, ...files] = process.argv.slice(2);
if (!schemaPath || files.length === 0) {
  console.error('Usage: validate-pipeline.js <schema.json> <file.yml>...');
  process.exit(2);
}

// unicodeRegExp:false because the schema carries patterns that are not valid with the "u" flag. / El esquema trae patrones inválidos con el flag "u".
const ajv = new Ajv({ strict: false, unicodeRegExp: false });
const validate = ajv.compile(JSON.parse(fs.readFileSync(schemaPath, 'utf8')));

function expand(node) {
  if (Array.isArray(node)) {
    const out = [];
    for (const item of node) {
      const keys = item && typeof item === 'object' && !Array.isArray(item) ? Object.keys(item) : [];
      if (keys.length === 1 && keys[0].startsWith('${{ if')) out.push(...expand(item[keys[0]]));
      else out.push(expand(item));
    }
    return out;
  }
  if (node && typeof node === 'object') {
    for (const key of Object.keys(node)) node[key] = expand(node[key]);
  }
  return node;
}

let failed = 0;
for (const file of files) {
  const doc = expand(YAML.parse(fs.readFileSync(file, 'utf8')));
  for (const p of doc && Array.isArray(doc.parameters) ? doc.parameters : []) {
    if (typeof p.default === 'boolean') p.default = String(p.default);
  }
  if (validate(doc)) {
    console.log(`OK   ${file}`);
  } else {
    failed++;
    console.log(`FAIL ${file}`);
    for (const e of (validate.errors || []).slice(0, 8)) console.log(`     ${e.instancePath || '/'} ${e.message}`);
  }
}
process.exit(failed ? 1 : 0);
