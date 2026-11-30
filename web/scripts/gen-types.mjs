import { mkdir, writeFile } from 'node:fs/promises';
import { dirname, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { compileFromFile } from 'json-schema-to-typescript';

const web = resolve(dirname(fileURLToPath(import.meta.url)), '..');
const schema = resolve(web, '../schemas/bridge.v1.json');
const target = resolve(web, 'src/bridge/generated/bridge.ts');

const compiled = await compileFromFile(schema, {
  bannerComment: '/* generated, do not edit */\n',
  additionalProperties: false,
  cwd: resolve(web, '..'),
});

await mkdir(dirname(target), { recursive: true });
const text = compiled.endsWith('\n') ? compiled : `${compiled}\n`;
await writeFile(target, text, 'utf8');
