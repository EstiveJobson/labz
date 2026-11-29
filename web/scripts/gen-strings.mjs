import { readFileSync } from 'node:fs';
import { mkdirSync, writeFileSync } from 'node:fs';
import { dirname, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const web = resolve(dirname(fileURLToPath(import.meta.url)), '..');
const source = resolve(web, '../src/Labz.App/Resources/Strings.pt-BR.resx');
const target = resolve(web, 'src/i18n/strings.pt-BR.json');
const xml = readFileSync(source, 'utf8');
const strings = { _comment: 'generated, do not edit' };

for (const match of xml.matchAll(/<data name="([^"]+)"[^>]*>\s*<value>([\s\S]*?)<\/value>/g)) {
  strings[match[1]] = decode(match[2]);
}

mkdirSync(dirname(target), { recursive: true });
writeFileSync(target, `${JSON.stringify(strings, null, 2)}\n`, 'utf8');

function decode(value) {
  return value
    .replaceAll('&lt;', '<')
    .replaceAll('&gt;', '>')
    .replaceAll('&quot;', '"')
    .replaceAll('&apos;', "'")
    .replaceAll('&amp;', '&');
}
