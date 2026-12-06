// Generates schemas/generated/bridge.v1.ts from schemas/bridge.v1.json.
// The output is committed; check-generated.mjs fails CI when it is stale.
import { readFile, writeFile, mkdir } from 'node:fs/promises';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { compile } from 'json-schema-to-typescript';

const repoRoot = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', '..');
export const schemaPath = path.join(repoRoot, 'schemas', 'bridge.v1.json');
export const outputPath = path.join(repoRoot, 'schemas', 'generated', 'bridge.v1.ts');

export async function generateBridgeTypes() {
  const schema = JSON.parse(await readFile(schemaPath, 'utf8'));
  const source = await compile(schema, 'BridgeMessage', {
    bannerComment:
      '/* Generated from schemas/bridge.v1.json by web/scripts/gen-types.mjs. Do not edit. */',
    additionalProperties: false,
    cwd: path.dirname(schemaPath),
    style: { singleQuote: true, endOfLine: 'lf' },
  });
  return source.replace(/\r\n/g, '\n');
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  const source = await generateBridgeTypes();
  await mkdir(path.dirname(outputPath), { recursive: true });
  await writeFile(outputPath, source, 'utf8');
  console.log(`Wrote ${path.relative(repoRoot, outputPath)}`);
}
