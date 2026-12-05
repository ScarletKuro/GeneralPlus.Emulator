// SPDX-License-Identifier: GPL-2.0-or-later
// Optional differential check using the standalone reference's disasm executable.
// Uses only synthetic images. Requires Node.js and the .NET SDK.
const fs = require('node:fs');
const path = require('node:path');
const childProcess = require('node:child_process');

if (process.argv.length < 3) {
    process.stderr.write('Usage: node scripts/verify-disassembler.cjs NATIVE_DISASM [OUTPUT_DIRECTORY]\n');
    process.exit(1);
}
const repository = path.resolve(__dirname, '..');
const referenceTool = path.resolve(process.argv[2]);
const outputDirectory = path.resolve(process.argv[3] || path.join(repository, 'artifacts/disassembler-reference'));
fs.mkdirSync(outputDirectory, { recursive: true });
childProcess.execFileSync('dotnet', ['build', 'tool/GeneralPlus.Debug', '-c', 'Release', '--nologo', '-v', 'quiet'],
    { cwd: repository, stdio: 'inherit' });
const boot = path.join(outputDirectory, 'synthetic-boot.bin');
fs.writeFileSync(boot, Buffer.alloc(8192));

// Images of three-word slots: every base opcode with one extension word, and
// the extended prefix with every second word.
const images = [0, 0x1234, 0xffff].map(extension => ({
    name: `opcodes with extension ${extension.toString(16)}`,
    slot: index => [index, extension, 0x1234]
}));
images.push({ name: 'extended instructions', slot: index => [0xff80, index, 0x1234] });

// The debugger prints "ADDRESS  WORDS(padded to 15) TEXT" per instruction.
const instructionLine = /^([0-9a-f]{6})  .{15} (.*)$/;
let checked = 0;
for (const [number, { name, slot }] of images.entries()) {
    const image = Buffer.alloc(0x100000, 0xff);
    for (let index = 0; index < 65536; index++) {
        slot(index).forEach((word, offset) => image.writeUInt16LE(word, index * 6 + offset * 2));
    }
    const rom = path.join(outputDirectory, `synthetic-${number}.bin`);
    fs.writeFileSync(rom, image);
    const output = childProcess.execFileSync(referenceTool, ['9000', '39000', '-', rom, boot],
        { encoding: 'utf8', maxBuffer: 128 * 1024 * 1024 });
    const reference = output.trimEnd().split(/\r?\n/).map(line => {
        const match = /^([0-9a-f]+)  (.*)$/.exec(line);
        if (!match) {
            throw new Error('Unrecognized reference output: ' + line);
        }
        return { address: parseInt(match[1], 16), text: match[2] };
    });
    const commands = [];
    for (let index = 0; index < reference.length; index += 4096) {
        commands.push(`disasm 0x${reference[index].address.toString(16)} ${Math.min(4096, reference.length - index)}`);
    }
    commands.push('quit');
    const script = path.join(outputDirectory, `commands-${number}.txt`);
    fs.writeFileSync(script, commands.join('\n'));
    const managed = childProcess.execFileSync('dotnet', [
        'tool/GeneralPlus.Debug/bin/Release/net11.0/GeneralPlus.Debug.dll',
        '--rom', rom, '--boot', boot, '--commands', script
    ], { cwd: repository, encoding: 'utf8', maxBuffer: 128 * 1024 * 1024 });
    let index = 0;
    for (const line of managed.split(/\r?\n/)) {
        if (line.startsWith('error:')) {
            throw new Error(line);
        }
        const match = instructionLine.exec(line);
        if (!match) {
            continue;
        }
        const actual = { address: parseInt(match[1], 16), text: match[2] };
        const expected = reference[index++];
        if (actual.address !== expected.address || actual.text !== expected.text) {
            throw new Error(JSON.stringify({ image: name, expected, actual }));
        }
    }
    if (index !== reference.length) {
        throw new Error(`${name}: ${index} managed instructions for ${reference.length} native ones`);
    }
    checked += index;
    process.stdout.write(`${name}: ${index} native/managed instructions match\n`);
}
process.stdout.write(`PASS: ${checked} reference disassemblies\n`);
