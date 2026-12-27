// SPDX-License-Identifier: Apache-2.0
// Runs the opcodes GeneralPlus.GhidraCheck recorded in Ghidra's emulator and compares the results.
//@category GeneralPlus

import java.io.PrintWriter;
import java.math.BigInteger;
import java.nio.file.Files;
import java.nio.file.Path;
import java.util.HashSet;
import java.util.Set;

import ghidra.app.emulator.EmulatorHelper;
import ghidra.app.script.GhidraScript;
import ghidra.pcode.emulate.BreakCallBack;
import ghidra.pcode.pcoderaw.PcodeOpRaw;
import ghidra.program.model.address.Address;
import ghidra.program.model.address.AddressRange;
import ghidra.program.model.address.AddressSet;
import ghidra.program.model.address.AddressSetView;
import ghidra.program.model.address.AddressSpace;

public class CompareOpcodes extends GhidraScript {
    private static final int SR = 6;
    private static final int PC = 7;
    private static final int FR = 16;
    private static final String[] REGISTERS = {
        "sp", "r1", "r2", "r3", "r4", "bp", "sr", "pc", "r8", "r9", "r10", "r11", "r12", "r13", "r14", "r15"
    };

    // Parts of SR and FR: name, lowest bit, mask.
    private static final Object[][] SR_PARTS = {
        { "ds", 10, 0x3f }, { "N_flag", 9, 1 }, { "Z_flag", 8, 1 }, { "S_flag", 7, 1 }, { "C_flag", 6, 1 }
    };
    private static final Object[][] FR_PARTS = {
        { "aq", 14, 1 }, { "secbank", 13, 1 }, { "fraction", 12, 1 }, { "fir_mov", 11, 1 }, { "sb", 7, 0xf },
        { "fiq_enable", 6, 1 }, { "irq_enable", 5, 1 }, { "irqnest", 4, 1 }, { "priority", 0, 0xf }
    };

    private AddressSpace memory;
    private EmulatorHelper emulator;

    @Override
    public void run() throws Exception {
        Path folder = Path.of(getScriptArgs()[0]);
        memory = currentProgram.getAddressFactory().getDefaultAddressSpace();
        int count = 0;
        int different = 0;
        int skipped = 0;
        // The emulator keeps decoded instructions by address.
        Set<String> used = new HashSet<>();
        try (PrintWriter report = new PrintWriter(folder.resolve("different.txt").toFile())) {
            for (String line : Files.readAllLines(folder.resolve("opcodes.txt"))) {
                String[] fields = line.split(" ", 7);
                count++;
                if (emulator == null || !used.add(fields[0])) {
                    startEmulator();
                    used.clear();
                    used.add(fields[0]);
                }

                String expectation = fields[5];
                String difference = compare(fields);
                if (difference == null) {
                    if (expectation.endsWith("optional")) {
                        skipped++;
                        continue;
                    }

                    difference = "not decoded";
                }

                if (!difference.isEmpty()) {
                    different++;
                    report.println(difference + " | " + line);
                } else if (expectation.equals("named")) {
                    // It decodes, but there is no result to compare.
                    skipped++;
                }
            }
        }

        emulator.dispose();
        println("RESULT " + count + " " + different + " " + skipped);
    }

    private void startEmulator() {
        if (emulator != null) {
            emulator.dispose();
        }

        emulator = new EmulatorHelper(currentProgram);
        emulator.registerCallOtherCallback("segment", new BreakCallBack() {
            @Override
            public boolean pcodeCallback(PcodeOpRaw op) {
                var state = emulate.getMemoryState();
                long segment = state.getValue(op.getInput(1)) & 0x3f;
                long offset = state.getValue(op.getInput(2)) & 0xffff;
                state.setValue(op.getOutput(), (segment << 16) + offset);
                return true;
            }
        });
        // Named operations have no effect to compare.
        emulator.registerDefaultCallOtherCallback(new BreakCallBack() {
            @Override
            public boolean pcodeCallback(PcodeOpRaw op) {
                return true;
            }
        });
    }

    /** The parts that differ, empty when none do, or null when the instruction does not decode. */
    private String compare(String[] fields) throws Exception {
        long start = Long.parseLong(fields[0], 16);
        long[] words = numbers(fields[1]);
        long[] before = numbers(fields[2]);
        long[] after = numbers(fields[3]);
        AddressSet touched = new AddressSet(word(start), word(start).add(words.length * 2 - 1));
        try {
            for (int index = 0; index < words.length; index++) {
                write(word(start + index), words[index]);
            }

            setRegisters(before, start);
            // Trackers add up unless the previous one is taken off.
            emulator.enableMemoryWriteTracking(false);
            emulator.enableMemoryWriteTracking(true);
            if (!emulator.step(monitor)) {
                return emulator.getLastError().contains("decode") ? null : emulator.getLastError();
            }

            StringBuilder difference = new StringBuilder();
            if (!fields[5].equals("named")) {
                compareRegisters(after, fields[5].startsWith("segment"), difference);
            }

            AddressSet expected = new AddressSet();
            if (!fields[4].equals("-")) {
                compareWrites(fields[4], expected, difference);
            }

            AddressSetView written = emulator.getTrackedMemoryWriteSet();
            for (AddressRange range : written) {
                if (range.getAddressSpace().equals(memory)) {
                    touched.add(range);
                }
            }

            AddressSet extra = touched.subtract(expected);
            extra.delete(word(start), word(start).add(words.length * 2 - 1));
            if (!extra.isEmpty()) {
                difference.append("extra write; ");
            }

            touched.add(expected);
            return difference.toString();
        } finally {
            restore(touched);
        }
    }

    private void setRegisters(long[] values, long start) {
        for (int index = 0; index < REGISTERS.length; index++) {
            if (index != SR && index != PC) {
                emulator.writeRegister(REGISTERS[index], values[index]);
            }
        }

        setParts(SR_PARTS, values[SR]);
        setParts(FR_PARTS, values[FR]);
        for (int index = 1; index <= 4; index++) {
            emulator.writeRegister("sr" + index, 0);
        }

        emulator.writeRegister(emulator.getPCRegister(), BigInteger.valueOf(start));
    }

    private void compareRegisters(long[] expected, boolean ignoreSegment, StringBuilder difference) {
        for (int index = 0; index < REGISTERS.length; index++) {
            if (index != SR && index != PC && read(REGISTERS[index]) != expected[index]) {
                difference.append(REGISTERS[index]).append("; ");
            }
        }

        compareParts(SR_PARTS, expected[SR], difference);
        compareParts(FR_PARTS, expected[FR], difference);
        long next = emulator.getExecutionAddress().getAddressableWordOffset();
        // An address outside the memory is an error too, even if the rest of it is right.
        long mask = ignoreSegment ? 0xffff : -1;
        if ((next & mask) != (expected[PC] & mask)) {
            difference.append("pc; ");
        }
    }

    private void compareWrites(String writes, AddressSet expected, StringBuilder difference) throws Exception {
        // The last write to an address is the one that stays.
        var last = new java.util.TreeMap<Long, Long>();
        for (String write : writes.split(",")) {
            int separator = write.indexOf('=');
            last.put(Long.parseLong(write.substring(0, separator), 16), Long.parseLong(write.substring(separator + 1), 16));
        }

        for (var write : last.entrySet()) {
            Address address = word(write.getKey());
            expected.add(address, address.add(1));
            byte[] bytes = emulator.readMemory(address, 2);
            if (((bytes[0] & 0xff) | ((bytes[1] & 0xff) << 8)) != write.getValue()) {
                difference.append("memory; ");
            }
        }
    }

    private void setParts(Object[][] parts, long value) {
        for (Object[] part : parts) {
            emulator.writeRegister((String) part[0], (value >> (Integer) part[1]) & (Integer) part[2]);
        }
    }

    private void compareParts(Object[][] parts, long value, StringBuilder difference) {
        for (Object[] part : parts) {
            if (read((String) part[0]) != ((value >> (Integer) part[1]) & (Integer) part[2])) {
                difference.append(part[0]).append("; ");
            }
        }
    }

    private long read(String register) {
        return emulator.readRegister(register).longValue() & 0xffff;
    }

    private void restore(AddressSet touched) {
        for (AddressRange range : touched) {
            for (long at = range.getMinAddress().getOffset() / 2; at <= range.getMaxAddress().getOffset() / 2; at++) {
                write(word(at), (at * 0x9e37L) ^ (at >> 5));
            }
        }
    }

    private void write(Address address, long value) {
        emulator.writeMemory(address, new byte[] { (byte) value, (byte) (value >> 8) });
    }

    private Address word(long offset) {
        return memory.getAddress(offset, true);
    }

    private static long[] numbers(String text) {
        String[] parts = text.split(",");
        long[] numbers = new long[parts.length];
        for (int index = 0; index < parts.length; index++) {
            numbers[index] = Long.parseLong(parts[index], 16);
        }

        return numbers;
    }
}
