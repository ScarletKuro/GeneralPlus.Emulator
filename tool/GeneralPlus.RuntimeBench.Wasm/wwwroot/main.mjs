// Runs the published benchmark under Node.js: node main.mjs [--seconds N] [--runs N]
import { dotnet } from './_framework/dotnet.js';

process.exitCode = await dotnet.withApplicationArguments(...process.argv.slice(2)).run();
