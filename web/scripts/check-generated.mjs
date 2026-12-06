// Fails when the committed generated types differ from what the schema produces now,
// including when the generated file is missing.
import { readFile } from 'node:fs/promises';
import path from 'node:path';
import { generateBridgeTypes, outputPath } from './gen-types.mjs';

const normalize = (text) => text.replace(/\r\n/g, '\n');

const expected = normalize(await generateBridgeTypes());
let actual;
try {
  actual = normalize(await readFile(outputPath, 'utf8'));
} catch {
  actual = undefined;
}

if (actual !== expected) {
  const name = path.basename(outputPath);
  console.error(
    actual === undefined
      ? `${name} is missing. Run "npm run gen:types" in web/ and commit the result.`
      : `${name} is stale. Run "npm run gen:types" in web/ and commit the result.`,
  );
  process.exit(1);
}

console.log('Generated files are up to date.');
