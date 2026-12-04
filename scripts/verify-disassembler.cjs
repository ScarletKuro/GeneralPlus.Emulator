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
let checked = 0;
for (const extension of [0, 0x1234, 0xffff]) {
    const image = Buffer.alloc(0x100000, 0xff);
    for (let opcode = 0; opcode < 65536; opcode++) {
        image.writeUInt16LE(opcode, opcode * 6);
        image.writeUInt16LE(extension, opcode * 6 + 2);
        image.writeUInt16LE(0x1234, opcode * 6 + 4);
    }
    const rom = path.join(outputDirectory, `synthetic-opcodes-${extension}.bin`);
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
        commands.push(JSON.stringify({ id: index, command: 'disasm',
            address: '0x' + reference[index].address.toString(16), count: Math.min(4096, reference.length - index) }));
    }
    const script = path.join(outputDirectory, 'commands.jsonl');
    fs.writeFileSync(script, commands.join('\n'));
    const managed = childProcess.execFileSync('dotnet', [
        'tool/GeneralPlus.Debug/bin/Release/net11.0/GeneralPlus.Debug.dll',
        '--rom', rom, '--boot', boot, '--commands', script
    ], { cwd: repository, encoding: 'utf8', maxBuffer: 128 * 1024 * 1024 });
    let index = 0;
    for (const line of managed.trim().split(/\r?\n/)) {
        const response = JSON.parse(line);
        if (!response.ok) {
            throw new Error(JSON.stringify(response));
        }
        for (const instruction of response.result) {
            const expected = reference[index++];
            if (instruction.address !== expected.address || instruction.text !== expected.text) {
                throw new Error(JSON.stringify({ extension, expected, actual: instruction }));
            }
        }
    }
    checked += index;
    process.stdout.write(`extension ${extension.toString(16)}: ${index} native/managed instructions match\n`);
}
process.stdout.write(`PASS: ${checked} reference disassemblies\n`);
