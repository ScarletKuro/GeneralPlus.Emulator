// Runs the published check under Node.js:
//   node --experimental-wasm-exnref main.mjs regressions
//   node --experimental-wasm-exnref main.mjs verify GAME [--save SAVE] [--frames N]
import { existsSync, readFileSync } from 'node:fs';
import { captureRuntime, compiledCode } from './compiled-code.js';
import { dotnet } from './_framework/dotnet.js';

// Before the runtime starts, so generated code can use its memory and table.
captureRuntime();
const runtime = await dotnet.withApplicationArguments(...process.argv.slice(2)).create();
runtime.setModuleImports('compiled-code', compiledCode);
// .NET sees only an in-memory file system; game and save files come through Node.
runtime.setModuleImports('host-files', { read: path => existsSync(path) ? new Uint8Array(readFileSync(path)) : null });
// An exception that ended Node itself has left it hanging at times, 3 in 400 runs.
try {
    process.exitCode = await runtime.runMain();
} catch (error) {
    console.error(String(error));
    process.exitCode = 1;
}
