// Runs the published benchmark under Node.js: node main.mjs [--seconds N] [--runs N] [--compiled] [--verify FRAMES]
import { captureRuntime, compiledCode } from './compiled-code.js';
import { dotnet } from './_framework/dotnet.js';

// Before the runtime starts, so generated code can use its memory and table.
captureRuntime();
const runtime = await dotnet.withApplicationArguments(...process.argv.slice(2)).create();
runtime.setModuleImports('compiled-code', compiledCode);
process.exitCode = await runtime.runMain();
