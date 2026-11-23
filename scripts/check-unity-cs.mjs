// Plain C# sanity pass (no compiler on this machine): every .cs under "My project/Assets" has balanced
// {} () [] outside comments, strings and char literals, and its `using` directives sit before the first
// declaration. The GOLIATH files must also be byte-identical to their unity/Assets sources.
//   node scripts/check-unity-cs.mjs
import fs from 'node:fs';
import path from 'node:path';

const root = path.resolve(path.dirname(new URL(import.meta.url).pathname), '..');
const project = path.join(root, 'My project', 'Assets');
const failures = [];

function walk(dir, out = []) {
  for (const e of fs.readdirSync(dir, { withFileTypes: true })) {
    const p = path.join(dir, e.name);
    if (e.isDirectory()) walk(p, out);
    else if (e.name.endsWith('.cs')) out.push(p);
  }
  return out;
}

// A scanner, not regexes: comments, "strings", @"verbatim", $"interpolated" and 'c' literals become
// blanks, newlines kept. Interpolation holes are dropped with their string (good enough for bracket counts).
function strip(text) {
  let out = '';
  let i = 0;
  const n = text.length;
  while (i < n) {
    const c = text[i];
    const d = text[i + 1];
    if (c === '/' && d === '/') {
      while (i < n && text[i] !== '\n') i++;
    } else if (c === '/' && d === '*') {
      const end = text.indexOf('*/', i + 2);
      const chunk = text.slice(i, end < 0 ? n : end + 2);
      out += chunk.replace(/[^\n]/g, '');
      i += chunk.length;
    } else if (c === '"' || ((c === '@' || c === '$') && (d === '"' || ((d === '@' || d === '$') && text[i + 2] === '"')))) {
      let j = i;
      let verbatim = false;
      while (text[j] !== '"') { if (text[j] === '@') verbatim = true; j++; }
      j++;
      while (j < n) {
        if (verbatim && text[j] === '"' && text[j + 1] === '"') j += 2;
        else if (!verbatim && text[j] === '\\') j += 2;
        else if (text[j] === '"') { j++; break; }
        else if (!verbatim && text[j] === '\n') break;
        else j++;
      }
      out += '""';
      i = j;
    } else if (c === "'") {
      let j = i + 1;
      if (text[j] === '\\') j += 2; else j++;
      while (j < n && text[j] !== "'" && j - i < 12) j++;
      out += "''";
      i = j + 1;
    } else {
      out += c;
      i++;
    }
  }
  return out;
}

const files = walk(project);
for (const f of files) {
  const rel = path.relative(root, f);
  const code = strip(fs.readFileSync(f, 'utf8'));
  for (const [o, c] of ['{}', '()', '[]']) {
    let depth = 0;
    let bad = false;
    for (const ch of code) {
      if (ch === o) depth++;
      else if (ch === c && --depth < 0) bad = true;
    }
    if (depth !== 0 || bad) failures.push(`${rel}: unbalanced ${o}${c}`);
  }
  const lines = code.split('\n');
  const firstDecl = lines.findIndex((l) => /^\s*(namespace|(public|internal|static|sealed|abstract|partial|\[)\b|class |struct |enum |interface )/.test(l));
  lines.forEach((l, i) => {
    if (/^\s*using\s+[\w.]+(\s*=\s*[\w.<>, ]+)?\s*;/.test(l) && firstDecl >= 0 && i > firstDecl && !/^\s{4,}/.test(l))
      failures.push(`${rel}:${i + 1}: using directive after the first declaration`);
  });
}

const pairs = [
  ['unity/Assets/Scripts', 'My project/Assets/Scripts'],
  ['unity/Assets/Editor', 'My project/Assets/Editor'],
];
let mirrored = 0;
for (const [src, dst] of pairs) {
  for (const name of fs.readdirSync(path.join(root, src)).filter((n) => n.endsWith('.cs'))) {
    const a = path.join(root, src, name);
    const b = path.join(root, dst, name);
    if (!fs.existsSync(b)) failures.push(`${dst}/${name}: missing (copy from ${src})`);
    else if (!fs.readFileSync(a).equals(fs.readFileSync(b))) failures.push(`${dst}/${name}: differs from ${src}`);
    else mirrored++;
  }
}

if (failures.length) {
  console.error(failures.join('\n'));
  process.exit(1);
}
console.log(`ok: ${files.length} .cs files under My project/Assets balanced, usings first; ${mirrored} GOLIATH files match unity/Assets`);
