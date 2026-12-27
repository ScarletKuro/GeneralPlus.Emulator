// SPDX-License-Identifier: Apache-2.0
// Completes a memory.bin written by "export stop" of the GeneralPlus debugger: adds the code that was
// replaced while the game ran as overlays, disassembles what ran, creates functions and names, and analyzes the rest.
// Import memory.bin with the language GeneralPlus-unSP, decline the analysis Ghidra offers, and run this.
//@category GeneralPlus

import java.io.File;
import java.io.FileInputStream;
import java.io.InputStream;
import java.nio.file.Files;
import java.util.ArrayList;
import java.util.HashMap;
import java.util.List;
import java.util.Map;

import ghidra.app.cmd.disassemble.DisassembleCommand;
import ghidra.app.cmd.function.CreateFunctionCmd;
import ghidra.app.script.GhidraScript;
import ghidra.program.model.address.Address;
import ghidra.program.model.address.AddressSet;
import ghidra.program.model.address.AddressSpace;
import ghidra.program.model.data.StringDataType;
import ghidra.program.model.data.TerminatedStringDataType;
import ghidra.program.model.listing.CodeUnit;
import ghidra.program.model.listing.Data;
import ghidra.program.model.listing.Function;
import ghidra.program.model.mem.MemoryBlock;
import ghidra.program.model.symbol.RefType;
import ghidra.program.model.symbol.SourceType;

public class LoadGeneralPlusExport extends GhidraScript {
    private static final long REGISTERS = 0x7000;
    private static final long REGISTERS_END = 0x8000;

    private final Map<String, AddressSpace> places = new HashMap<>();

    @Override
    public void run() throws Exception {
        String[] arguments = getScriptArgs();
        File folder = arguments.length > 0 ? new File(arguments[0]) : new File(currentProgram.getExecutablePath()).getParentFile();
        File list = new File(folder, "code.txt");
        if (!list.isFile()) {
            folder = askDirectory("Folder written by export stop", "Load");
            list = new File(folder, "code.txt");
        }

        List<String[]> lines = new ArrayList<>();
        for (String line : Files.readAllLines(list.toPath())) {
            if (!line.startsWith("#")) {
                lines.add(line.split("\t", -1));
            }
        }

        AddressSpace memory = currentProgram.getAddressFactory().getDefaultAddressSpace();
        places.put("memory", memory);
        separateRegisters(memory);

        // Code in memory.bin may refer to code that was replaced: what is there now does not belong to it.
        AddressSet followed = new AddressSet(currentProgram.getMemory());
        AddressSet starts = new AddressSet();
        List<String[]> functions = new ArrayList<>();
        for (String[] line : lines) {
            switch (line[0]) {
                case "overlay":
                    long start = number(line[2]);
                    long words = number(line[3]);
                    followed.delete(memory.getAddress(start, true), memory.getAddress(start + words - 1, true).add(1));
                    followed.add(addOverlay(memory, new File(folder, line[4]), line[1], start, words));
                    break;
                case "code":
                    starts.add(address(line[1], line[2]));
                    break;
                case "function":
                    functions.add(line);
                    break;
                default:
                    break;
            }
        }

        // First exactly what ran, then the branches that did not.
        new DisassembleCommand(starts, starts, false).applyTo(currentProgram, monitor);
        for (String[] line : lines) {
            if (line[0].equals("code") && getInstructionAt(address(line[1], line[2])) == null) {
                disassembleOne(address(line[1], line[2]));
            }
        }
        followBranches(starts, followed);

        for (String[] line : functions) {
            addFunction(address(line[1], line[2]), line[3].equals("-") ? null : line[3]);
        }

        for (String[] line : lines) {
            addName(line, memory);
        }

        analyzeAll(currentProgram);
        removeByteStrings();
        runScript("DeclareParameters.java");

        int missing = 0;
        for (String[] line : lines) {
            if (line[0].equals("code") && getInstructionAt(address(line[1], line[2])) == null) {
                missing++;
            }
        }
        println("LOADED " + starts.getNumAddresses() + " instructions (" + missing + " not decoded), "
            + functions.size() + " functions, " + (places.size() - 1) + " overlays.");
    }

    /**
     * The analysis also looks for text with 8-bit characters. The CPU cannot address those, and functions
     * that refer to such data fail to decompile.
     */
    private void removeByteStrings() throws Exception {
        List<Data> found = new ArrayList<>();
        for (Data data : currentProgram.getListing().getDefinedData(true)) {
            if (data.getDataType() instanceof StringDataType || data.getDataType() instanceof TerminatedStringDataType) {
                found.add(data);
            }
        }
        for (Data data : found) {
            clearListing(data.getMinAddress(), data.getMaxAddress());
        }
    }

    private void separateRegisters(AddressSpace memory) throws Exception {
        MemoryBlock block = currentProgram.getMemory().getBlock(memory.getAddress(REGISTERS, true));
        block.setName("ram");
        block.setExecute(true);
        currentProgram.getMemory().split(block, memory.getAddress(REGISTERS, true));
        MemoryBlock registers = currentProgram.getMemory().getBlock(memory.getAddress(REGISTERS, true));
        registers.setName("registers");
        currentProgram.getMemory().split(registers, memory.getAddress(REGISTERS_END, true));
        currentProgram.getMemory().getBlock(memory.getAddress(REGISTERS_END, true)).setName("memory");
        registers = currentProgram.getMemory().getBlock(memory.getAddress(REGISTERS, true));
        registers.setExecute(false);
        // Reading a register can give a different value each time.
        registers.setVolatile(true);
    }

    private AddressSet addOverlay(AddressSpace memory, File file, String name, long start, long words) throws Exception {
        try (InputStream input = new FileInputStream(file)) {
            MemoryBlock block = currentProgram.getMemory().createInitializedBlock(
                name, memory.getAddress(start, true), input, words * 2, monitor, true);
            block.setPermissions(true, true, true);
            places.put(name, block.getStart().getAddressSpace());
            return new AddressSet(block.getStart(), block.getEnd());
        }
    }

    private void disassembleOne(Address address) {
        AddressSet one = new AddressSet(address);
        new DisassembleCommand(one, null, false).applyTo(currentProgram, monitor);
    }

    private void followBranches(AddressSet starts, AddressSet followed) {
        AddressSet targets = new AddressSet();
        for (Address start : starts.getAddresses(true)) {
            var instruction = getInstructionAt(start);
            if (instruction == null) {
                continue;
            }
            add(targets, followed, instruction.getFallThrough());
            for (Address flow : instruction.getFlows()) {
                add(targets, followed, flow);
            }
        }
        new DisassembleCommand(targets, followed, true).applyTo(currentProgram, monitor);
    }

    private void add(AddressSet targets, AddressSet followed, Address address) {
        if (address != null && followed.contains(address) && getInstructionContaining(address) == null) {
            targets.add(address);
        }
    }

    private void addFunction(Address address, String name) throws Exception {
        if (getFunctionAt(address) == null) {
            new CreateFunctionCmd(address).applyTo(currentProgram, monitor);
        }
        Function function = getFunctionAt(address);
        if (function != null && name != null) {
            function.setName(String.format("%s_%06x", name, address.getAddressableWordOffset()), SourceType.IMPORTED);
        }
    }

    private void addName(String[] line, AddressSpace memory) throws Exception {
        switch (line[0]) {
            case "call":
            case "jump":
                boolean isDirect = getInstructionAt(address(line[1], line[2])) != null
                    && getInstructionAt(address(line[1], line[2])).getFlows().length > 0;
                RefType type = line[0].equals("jump") ? RefType.COMPUTED_JUMP
                    : isDirect ? RefType.UNCONDITIONAL_CALL : RefType.COMPUTED_CALL;
                currentProgram.getReferenceManager().addMemoryReference(
                    address(line[1], line[2]), address(line[3], line[4]), type, SourceType.IMPORTED, CodeUnit.MNEMONIC);
                break;
            case "register":
            case "label":
                Address address = memory.getAddress(number(line[1]), true);
                Function function = getFunctionAt(address);
                if (function != null) {
                    function.setName(line[2], SourceType.IMPORTED);
                } else {
                    createLabel(address, line[2], true, SourceType.IMPORTED);
                }
                if (line.length > 3 && !line[3].isEmpty()) {
                    setPlateComment(address, line[3]);
                }
                break;
            default:
                break;
        }
    }

    private Address address(String place, String offset) {
        return places.get(place).getAddress(number(offset), true);
    }

    private static long number(String text) {
        return Long.parseLong(text, 16);
    }
}
