// SPDX-License-Identifier: GPL-2.0-or-later
// Installs generated WebAssembly into the .NET runtime of this worker (the
// "compiled-code" module that BrowserBlockCompiler imports). Generated modules import
// the runtime's memory and their function goes into the runtime's function
// table, so C# calls it without JavaScript on the call path.
//
// The runtime exposes neither its memory nor its table publicly. captureRuntime
// must run before the runtime starts: it wraps WebAssembly.instantiate to keep
// the runtime's instance. BrowserBlockCompiler self-tests this and falls back to the
// interpreter if anything is missing.

let memory = null;
let table = null;
// Table slots of released functions, reused before the table grows.
const free = [];

export function captureRuntime() {
    const keep = (imports, result) => {
        const exports = (result.instance ?? result)?.exports;
        if (!table && exports) {
            const env = imports?.env ?? {};
            const foundTable = exports.__indirect_function_table ?? env.__indirect_function_table;
            const foundMemory = exports.memory ?? env.memory
                ?? Object.values(env).find(value => value instanceof WebAssembly.Memory);
            if (foundTable instanceof WebAssembly.Table && foundMemory instanceof WebAssembly.Memory) {
                table = foundTable;
                memory = foundMemory;
            }
        }
        return result;
    };
    const instantiate = WebAssembly.instantiate;
    WebAssembly.instantiate = async (source, imports) => keep(imports, await instantiate(source, imports));
    const instantiateStreaming = WebAssembly.instantiateStreaming;
    if (instantiateStreaming) {
        WebAssembly.instantiateStreaming = async (source, imports) => keep(imports, await instantiateStreaming(source, imports));
    }
}

export const compiledCode = {
    isAvailable: () => table !== null && memory !== null,
    install: bytes => {
        const instance = new WebAssembly.Instance(new WebAssembly.Module(bytes), { env: { memory } });
        const index = free.length > 0 ? free.pop() : table.grow(1);
        table.set(index, instance.exports.run);
        return index;
    },
    // Drops the table's reference, so the module can be collected, and keeps the slot for reuse.
    release: index => {
        table.set(index, null);
        free.push(index);
    },
};
