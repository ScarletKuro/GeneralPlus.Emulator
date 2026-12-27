// SPDX-License-Identifier: GPL-2.0-or-later
// Looks in the decompiled code of the program from CallProgram.cs for what expected.txt lists.
// Arguments: the folder of the export. Started by scripts/check-ghidra.ps1 after LoadGeneralPlusExport.java.
//@category GeneralPlus

import java.nio.file.Files;
import java.nio.file.Path;
import java.util.HashMap;
import java.util.Map;

import ghidra.app.decompiler.DecompInterface;
import ghidra.app.script.GhidraScript;
import ghidra.program.model.listing.Function;
import ghidra.program.model.symbol.SourceType;

public class CheckCalls extends GhidraScript {
    @Override
    public void run() throws Exception {
        Map<String, Function> functions = new HashMap<>();
        for (Function function : currentProgram.getFunctionManager().getFunctions(true)) {
            String version = function.getEntryPoint().getAddressSpace().isOverlaySpace() ? "earlier" : "current";
            String name = String.format("%s_%06x", version, function.getEntryPoint().getAddressableWordOffset());
            function.setName(name, SourceType.USER_DEFINED);
            functions.put(name, function);
        }

        DecompInterface decompiler = new DecompInterface();
        decompiler.openProgram(currentProgram);
        int found = 0;
        int missing = 0;
        for (String line : Files.readAllLines(Path.of(getScriptArgs()[0], "expected.txt"))) {
            String[] fields = line.split("\t");
            var result = decompiler.decompileFunction(functions.get(fields[0]), 30, monitor).getDecompiledFunction();
            String code = result == null ? "" : result.getC();
            println("CODE " + code);
            // Behind the declaration, which names the function itself.
            int position = Math.max(code.indexOf('{'), 0);
            for (int index = 1; index < fields.length; index++) {
                int next = code.indexOf(fields[index], position);
                if (next < 0) {
                    println("MISSING " + fields[0] + ": " + fields[index]);
                    missing++;
                } else {
                    position = next + fields[index].length();
                    found++;
                }
            }
        }
        decompiler.dispose();
        println("CALLS " + found + " found, " + missing + " missing");
    }
}
