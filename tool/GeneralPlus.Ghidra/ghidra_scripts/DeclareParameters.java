// SPDX-License-Identifier: Apache-2.0
// Declares the parameters of every function as its own code uses them. Without this the decompiler guesses the
// arguments at each call, and misses some. Two words that a function joins into an address become one far
// pointer. Arguments that a function ignores are declared too when most callers pass the same number. What you or an import declared is left alone. Can be run again after adding functions.
//@category GeneralPlus

import java.util.ArrayList;
import java.util.Collections;
import java.util.HashMap;
import java.util.HashSet;
import java.util.Iterator;
import java.util.List;
import java.util.Map;
import java.util.Set;
import java.util.TreeMap;
import java.util.regex.Matcher;
import java.util.regex.Pattern;

import ghidra.app.decompiler.DecompInterface;
import ghidra.app.script.GhidraScript;
import ghidra.program.model.address.Address;
import ghidra.program.model.data.DataType;
import ghidra.program.model.data.Pointer32DataType;
import ghidra.program.model.data.Undefined2DataType;
import ghidra.program.model.listing.Function;
import ghidra.program.model.listing.Instruction;
import ghidra.program.model.listing.ParameterImpl;
import ghidra.program.model.listing.Variable;
import ghidra.program.model.pcode.HighFunction;
import ghidra.program.model.pcode.HighParam;
import ghidra.program.model.pcode.HighSymbol;
import ghidra.program.model.pcode.PcodeOp;
import ghidra.program.model.pcode.PcodeOpAST;
import ghidra.program.model.pcode.Varnode;
import ghidra.program.model.symbol.SourceType;

public class DeclareParameters extends GhidraScript {
    private static final Pattern CLEANUP = Pattern.compile("sp\\s*\\+=\\s*((?:0x)?[0-9a-fA-F]+)");
    private static final int MOST_PASSES = 6;
    private static final int MOST_STEPS = 12;
    private static final int FIRST_PARAMETER = 6;
    private static final int WORD = 2;
    private final Set<Function> declared = new HashSet<>();
    private final Map<Function, List<Integer>> passedWords = new HashMap<>();
    private int pointers;

    @Override
    public void run() throws Exception {
        // A function that only passes a pointer on is recognized once the called function is declared.
        countPassedWords();
        for (int pass = 0; pass < MOST_PASSES && declareOnce(); pass++) {
            monitor.checkCancelled();
        }
        println("DECLARED " + declared.size() + " functions, " + pointers + " far pointers.");
    }

    /** The caller removes what it passed from the stack: the instruction after the call tells how much that was. */
    private void countPassedWords() throws Exception {
        for (Instruction call : currentProgram.getListing().getInstructions(true)) {
            monitor.checkCancelled();
            Address[] targets = call.getFlowType().isCall() ? call.getFlows() : new Address[0];
            Instruction next = targets.length == 1 ? getInstructionAt(call.getMaxAddress().next()) : null;
            Function function = next == null ? null : getFunctionAt(targets[0]);
            if (function == null) {
                continue;
            }
            Matcher cleanup = CLEANUP.matcher(next.toString());
            if (cleanup.matches()) {
                passedWords.computeIfAbsent(function, key -> new ArrayList<>()).add(Integer.decode(cleanup.group(1)));
            }
        }
    }

    /** How many words more than half of the callers pass, otherwise 0: one instruction can clean up after several calls. */
    private int agreedWords(Function function) {
        List<Integer> counts = passedWords.getOrDefault(function, List.of());
        for (int count : new HashSet<>(counts)) {
            int callers = Collections.frequency(counts, count);
            if (callers > 1 && 2 * callers > counts.size()) {
                return count;
            }
        }
        return 0;
    }

    private boolean declareOnce() throws Exception {
        DecompInterface decompiler = new DecompInterface();
        boolean changed = false;
        try {
            decompiler.openProgram(currentProgram);
            for (Function function : currentProgram.getFunctionManager().getFunctions(true)) {
                monitor.checkCancelled();
                SourceType source = function.getSignatureSource();
                if (function.isThunk() || source == SourceType.USER_DEFINED || source == SourceType.IMPORTED) {
                    continue;
                }
                HighFunction high = decompiler.decompileFunction(function, 15, monitor).getHighFunction();
                if (high != null && !hasBadInstruction(function) && declare(function, high)) {
                    changed = true;
                }
            }
        } finally {
            decompiler.dispose();
        }
        return changed;
    }

    /** Code that was not recorded: what is left of the function may not use all its parameters. */
    private boolean hasBadInstruction(Function function) {
        for (var instruction : currentProgram.getListing().getInstructions(function.getBody(), true)) {
            var next = instruction.getFallThrough();
            if (next != null && getInstructionAt(next) == null) {
                return true;
            }
        }
        return false;
    }

    /** Joined values that are used as an address. */
    private static List<PcodeOp> joinedPointers(HighFunction high) {
        List<PcodeOp> joined = new ArrayList<>();
        Iterator<PcodeOpAST> operations = high.getPcodeOps();
        while (operations.hasNext()) {
            PcodeOp operation = operations.next();
            if (operation.getOpcode() == PcodeOp.PIECE && operation.getOutput().getSize() == 2 * WORD
                && isPointer(operation.getOutput())) {
                joined.add(operation);
            }
        }
        return joined;
    }

    private boolean declare(Function function, HighFunction high) throws Exception {
        TreeMap<Integer, DataType> parameters = new TreeMap<>();
        for (int i = 0; i < high.getLocalSymbolMap().getNumParams(); i++) {
            HighSymbol symbol = high.getLocalSymbolMap().getParamSymbol(i);
            if (!symbol.getStorage().isStackStorage()) {
                return false;
            }
            parameters.put(symbol.getStorage().getStackOffset(), symbol.getDataType());
        }

        boolean found = false;
        for (PcodeOp joined : joinedPointers(high)) {
            int bank = parameterOffset(origin(joined.getInput(0)));
            int offset = parameterOffset(origin(joined.getInput(1)));
            if (offset < FIRST_PARAMETER || bank != offset + WORD || !isWord(parameters, offset) || !isWord(parameters, bank)) {
                continue;
            }
            parameters.remove(bank);
            parameters.put(offset, new Pointer32DataType(Undefined2DataType.dataType));
            pointers++;
            found = true;
        }
        if (!declared.add(function) && !found) {
            return false;
        }

        List<Variable> list = new ArrayList<>();
        int next = FIRST_PARAMETER;
        for (var parameter : parameters.entrySet()) {
            // A parameter the function does not use still takes its place.
            for (; next < parameter.getKey(); next += WORD) {
                list.add(new ParameterImpl(null, Undefined2DataType.dataType, currentProgram));
            }
            list.add(new ParameterImpl(null, parameter.getValue(), currentProgram));
            next += Math.max(WORD, (parameter.getValue().getLength() + 1) / WORD * WORD);
        }
        for (int end = FIRST_PARAMETER + agreedWords(function) * WORD; next < end; next += WORD) {
            list.add(new ParameterImpl(null, Undefined2DataType.dataType, currentProgram));
        }
        function.setCallingConvention(currentProgram.getCompilerSpec().getDefaultCallingConvention().getName());
        function.replaceParameters(list, Function.FunctionUpdateType.DYNAMIC_STORAGE_ALL_PARAMS, true, SourceType.ANALYSIS);
        return true;
    }

    private static boolean isWord(TreeMap<Integer, DataType> parameters, int offset) {
        DataType type = parameters.get(offset);
        return type != null && type.getLength() <= WORD;
    }

    /** Whether the joined value is an address, directly or as an argument that is declared as one. */
    private static boolean isPointer(Varnode joined) {
        for (Varnode value : reachedFrom(joined)) {
            Iterator<PcodeOp> uses = value.getDescendants();
            while (uses.hasNext()) {
                PcodeOp use = uses.next();
                boolean isAccess = use.getOpcode() == PcodeOp.LOAD || use.getOpcode() == PcodeOp.STORE;
                if (isAccess && value.equals(use.getInput(1))) {
                    return true;
                }
                if (use.getOpcode() == PcodeOp.CALL && value.getHigh() != null
                    && value.getHigh().getDataType() instanceof ghidra.program.model.data.Pointer) {
                    return true;
                }
            }
        }
        return false;
    }

    private static List<Varnode> reachedFrom(Varnode first) {
        List<Varnode> values = new ArrayList<>(List.of(first));
        for (int i = 0; i < values.size() && values.size() < MOST_STEPS; i++) {
            Iterator<PcodeOp> uses = values.get(i).getDescendants();
            while (uses.hasNext()) {
                PcodeOp use = uses.next();
                switch (use.getOpcode()) {
                    case PcodeOp.COPY:
                    case PcodeOp.CAST:
                    case PcodeOp.INT_ADD:
                    case PcodeOp.PTRADD:
                    case PcodeOp.PTRSUB:
                    case PcodeOp.MULTIEQUAL:
                        if (!values.contains(use.getOutput())) {
                            values.add(use.getOutput());
                        }
                        break;
                    default:
                        break;
                }
            }
        }
        return values;
    }

    /** The stack offset of the parameter a value is, or -1 when it is something else. */
    private static int parameterOffset(Varnode value) {
        if (value == null || value.getDef() != null || !(value.getHigh() instanceof HighParam parameter)) {
            return -1;
        }
        HighSymbol symbol = parameter.getSymbol();
        return symbol != null && symbol.getStorage().isStackStorage() ? symbol.getStorage().getStackOffset() : -1;
    }

    /** The parameter or variable a word comes from, also when something small was added; otherwise null. */
    private static Varnode origin(Varnode value) {
        for (int step = 0; step < MOST_STEPS; step++) {
            PcodeOp definition = value.getDef();
            if (definition == null || value.getAddress().isMemoryAddress()) {
                return value;
            }
            switch (definition.getOpcode()) {
                case PcodeOp.COPY:
                case PcodeOp.CAST:
                    value = definition.getInput(0);
                    break;
                case PcodeOp.INT_ADD:
                    if (!isStep(definition.getInput(1))) {
                        return null;
                    }
                    value = definition.getInput(0);
                    break;
                default:
                    return null;
            }
        }
        return null;
    }

    /** A constant, or the carry of the addition to the pointer's other half. */
    private static boolean isStep(Varnode added) {
        PcodeOp definition = added.getDef();
        return added.isConstant() || (definition != null && (definition.getOpcode() == PcodeOp.INT_ZEXT
            || (definition.getOpcode() == PcodeOp.CAST && isStep(definition.getInput(0)))));
    }
}
