// SPDX-License-Identifier: Apache-2.0
// Uses the assertions left in a game to tell which source file its functions come from. Put the cursor on the
// function the game calls when an assertion fails, one that takes a file name, a line number and the text of the
// condition, and run this. The calls then show those texts, and each function that contains such a call gets a
// comment with its source file and the lines.
//@category GeneralPlus

import java.util.ArrayList;
import java.util.List;
import java.util.Map;
import java.util.TreeMap;

import ghidra.app.decompiler.DecompInterface;
import ghidra.app.script.GhidraScript;
import ghidra.program.model.address.Address;
import ghidra.program.model.data.Pointer32DataType;
import ghidra.program.model.data.UnsignedIntegerDataType;
import ghidra.program.model.data.VoidDataType;
import ghidra.program.model.data.WideChar16DataType;
import ghidra.program.model.listing.Function;
import ghidra.program.model.listing.ParameterImpl;
import ghidra.program.model.listing.Variable;
import ghidra.program.model.pcode.HighFunction;
import ghidra.program.model.pcode.PcodeOp;
import ghidra.program.model.pcode.PcodeOpAST;
import ghidra.program.model.pcode.Varnode;
import ghidra.program.model.symbol.SourceType;

public class NameSourcesFromAssertions extends GhidraScript {
    private static final int LONGEST_TEXT = 260;

    @Override
    public void run() throws Exception {
        String[] arguments = getScriptArgs();
        Address address = arguments.length > 0
            ? currentProgram.getAddressFactory().getDefaultAddressSpace().getAddress(Long.parseLong(arguments[0], 16), true)
            : currentAddress;
        Function handler = getFunctionContaining(address);
        if (handler == null) {
            printerr("Put the cursor on the function that is called when an assertion fails.");
            return;
        }
        declare(handler);

        int functions = 0;
        DecompInterface decompiler = new DecompInterface();
        try {
            decompiler.openProgram(currentProgram);
            for (Function caller : handler.getCallingFunctions(monitor)) {
                monitor.checkCancelled();
                HighFunction high = decompiler.decompileFunction(caller, 30, monitor).getHighFunction();
                Map<String, List<Long>> sources = high == null ? Map.of() : sources(high, handler);
                if (sources.isEmpty()) {
                    continue;
                }
                List<String> lines = new ArrayList<>();
                sources.forEach((file, numbers) -> lines.add("Source: " + file + ", assertions in lines " + numbers));
                caller.setComment(String.join("\n", lines));
                println("SOURCE\t" + caller.getEntryPoint() + "\t" + String.join("\t", sources.keySet()));
                functions++;
            }
        } finally {
            decompiler.dispose();
        }
        println("SOURCES of " + functions + " functions.");
    }

    private void declare(Function handler) throws Exception {
        var text = new Pointer32DataType(WideChar16DataType.dataType);
        List<Variable> parameters = List.of(
            new ParameterImpl("file", text, currentProgram),
            new ParameterImpl("line", UnsignedIntegerDataType.dataType, currentProgram),
            new ParameterImpl("condition", text, currentProgram));
        handler.setCallingConvention(currentProgram.getCompilerSpec().getDefaultCallingConvention().getName());
        handler.replaceParameters(parameters, Function.FunctionUpdateType.DYNAMIC_STORAGE_ALL_PARAMS, true, SourceType.USER_DEFINED);
        handler.setReturnType(VoidDataType.dataType, SourceType.USER_DEFINED);
        if (handler.getSymbol().getSource() == SourceType.DEFAULT) {
            handler.setName("assertion_failed", SourceType.USER_DEFINED);
        }
    }

    private Map<String, List<Long>> sources(HighFunction high, Function handler) {
        Map<String, List<Long>> sources = new TreeMap<>();
        var operations = high.getPcodeOps();
        while (operations.hasNext()) {
            PcodeOpAST operation = operations.next();
            boolean isAssertion = operation.getOpcode() == PcodeOp.CALL && operation.getNumInputs() > 2
                && operation.getInput(0).getAddress().equals(handler.getEntryPoint());
            if (!isAssertion || !operation.getInput(2).isConstant()) {
                continue;
            }
            String file = text(operation.getInput(1));
            if (file != null) {
                sources.computeIfAbsent(file, key -> new ArrayList<>()).add(operation.getInput(2).getOffset());
            }
        }
        sources.values().forEach(numbers -> numbers.sort(null));
        return sources;
    }

    /** The 16-bit characters a constant pointer refers to, or null when it is not constant or not text. */
    private String text(Varnode pointer) {
        while (pointer.getDef() != null
            && (pointer.getDef().getOpcode() == PcodeOp.COPY || pointer.getDef().getOpcode() == PcodeOp.CAST
                || pointer.getDef().getOpcode() == PcodeOp.PTRSUB)) {
            pointer = pointer.getDef().getInput(pointer.getDef().getNumInputs() - 1);
        }
        if (!pointer.isConstant() && !pointer.getAddress().isMemoryAddress()) {
            return null;
        }
        Address start = pointer.isConstant()
            ? currentProgram.getAddressFactory().getDefaultAddressSpace().getAddress(pointer.getOffset(), true)
            : pointer.getAddress();
        StringBuilder text = new StringBuilder();
        try {
            for (int i = 0; i < LONGEST_TEXT; i++) {
                int character = getShort(start.add(2L * i)) & 0xffff;
                if (character == 0) {
                    return text.length() > 0 ? text.toString() : null;
                }
                if (character < ' ' || character > '~') {
                    return null;
                }
                text.append((char) character);
            }
        } catch (Exception outside) {
            return null;
        }
        return null;
    }
}
