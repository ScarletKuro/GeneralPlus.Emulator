// SPDX-License-Identifier: GPL-2.0-or-later
// Calls a generated function by its index in the runtime's function table.
// C# reaches this through a plain native call; calling the table entry through
// a C# function pointer takes Mono's much slower unmanaged-call path.
// A negative result chains: the generated code has set the context up for
// the next block, whose function is the result negated (WasmBlockCompiler).
typedef int (*compiled_function)(int context);

int gp_compiled_run(int function, int context)
{
    int exit = ((compiled_function)function)(context);
    while (exit < 0)
    {
        exit = ((compiled_function)(-exit))(context);
    }
    return exit;
}
