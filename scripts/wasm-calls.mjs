// Lists the functions a disassembled WebAssembly function calls, by name and
// count, to see what the AOT compiler left as calls instead of inlining.
//
//   node scripts/wasm-calls.mjs MODULE.wasm DISASSEMBLY.txt
//
// MODULE.wasm is dotnet.native.*.wasm from a publish with
// -p:WasmNativeStrip=false, which keeps the name section. DISASSEMBLY.txt is
// llvm-objdump output for one function; see docs/DEVELOPMENT_TOOLS.md.
import fs from 'node:fs';

const [modulePath, disassemblyPath] = process.argv.slice(2);
if (!modulePath || !disassemblyPath) {
  console.error('usage: node scripts/wasm-calls.mjs MODULE.wasm DISASSEMBLY.txt');
  process.exit(1);
}

const bytes = fs.readFileSync(modulePath);
let position = 8;

function unsigned() {
  let result = 0;
  let shift = 0;
  let byte;
  do {
    byte = bytes[position++];
    result |= (byte & 0x7f) << shift;
    shift += 7;
  } while (byte & 0x80);
  return result >>> 0;
}

function name() {
  const length = unsigned();
  const text = bytes.toString('utf8', position, position + length);
  position += length;
  return text;
}

// Function indexes count imported functions first, then defined ones.
const imports = [];
const names = new Map();
while (position < bytes.length) {
  const section = bytes[position++];
  const end = unsigned() + position;
  if (section === 2) {
    const count = unsigned();
    for (let index = 0; index < count; index++) {
      const module = name();
      const field = name();
      const kind = bytes[position++];
      if (kind === 0) {
        unsigned();
        imports.push(`${module}.${field}`);
      } else if (kind === 1) {
        position++;
        const flags = unsigned();
        unsigned();
        if (flags & 1) unsigned();
      } else if (kind === 2) {
        const flags = unsigned();
        unsigned();
        if (flags & 1) unsigned();
      } else if (kind === 3) {
        position += 2;
      } else if (kind === 4) {
        position++;
        unsigned();
      }
    }
  } else if (section === 0 && name() === 'name') {
    while (position < end) {
      const subsection = bytes[position++];
      const subsectionEnd = unsigned() + position;
      if (subsection === 1) {
        const count = unsigned();
        for (let index = 0; index < count; index++) {
          const functionIndex = unsigned();
          names.set(functionIndex, name());
        }
      }
      position = subsectionEnd;
    }
  }
  position = end;
}
if (names.size === 0) {
  console.error('The module has no name section: publish with -p:WasmNativeStrip=false.');
  process.exit(1);
}

const counts = new Map();
for (const line of fs.readFileSync(disassemblyPath, 'utf8').split('\n')) {
  const match = /\bcall\s+(\d+)\b/.exec(line);
  if (match) {
    const index = Number(match[1]);
    const target = index < imports.length ? `import ${imports[index]}` : names.get(index) ?? `function ${index}`;
    counts.set(target, (counts.get(target) ?? 0) + 1);
  }
}
for (const [target, count] of [...counts].sort((a, b) => b[1] - a[1])) {
  console.log(`${String(count).padStart(5)}  ${target}`);
}
