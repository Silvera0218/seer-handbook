"""Replay the damage arithmetic of Fire Dict 2.2.0 using a locally supplied APK."""
import argparse
import hashlib
from pathlib import Path
import struct
import zipfile


LIB_SHA256 = "4e7c2138f9f7d739c002900a4f2eb9f415e6fcd674ed2a7a228e426dcc14e165"


def read_code(apk):
    with zipfile.ZipFile(apk) as archive:
        library = archive.read("lib/arm64-v8a/libapp.so")
    if hashlib.sha256(library).hexdigest() != LIB_SHA256:
        raise ValueError("This check requires the arm64 calculator from Fire Dict 2.2.0 build 2021.")
    # In this exact ELF, the executable segment has identical VA and file offsets.
    return library[0xABB000:0xABD000]


def replay(code, power, attack, defense, *, stab=1, critical=1, relation=1,
           attack_trait=1, boost=0, independent=1, defense_trait=1, reduction=0):
    from unicorn import Uc, UC_ARCH_ARM64, UC_MODE_ARM, UC_HOOK_CODE
    from unicorn import arm64_const as arm

    cpu = Uc(UC_ARCH_ARM64, UC_MODE_ARM)
    page, pool, frame = 0xABB000, 0x1000000, 0x2001000
    cpu.mem_map(page, len(code))
    cpu.mem_write(page, code)
    cpu.mem_map(pool, 0x34000)
    cpu.mem_map(frame - 0x1000, 0x2000)
    cpu.reg_write(arm.UC_ARM64_REG_X27, pool)
    cpu.reg_write(arm.UC_ARM64_REG_X29, frame)

    # Restore the snapshot's two double literals and the inputs prepared by Dart.
    cpu.mem_write(pool + 0x32090, struct.pack("<d", 0.84))
    cpu.mem_write(pool + 0xE490, struct.pack("<d", 100))
    cpu.mem_write(frame - 24, struct.pack("<q", power))
    inputs = {
        -184: attack, -224: defense, -176: stab, -192: critical, -168: attack_trait,
        -200: boost, -160: independent, -216: defense_trait, -208: (100 - reduction) / 100,
    }
    for offset, value in inputs.items():
        cpu.mem_write(frame + offset, struct.pack("<d", value))
    cpu.reg_write(arm.UC_ARM64_REG_D0, int.from_bytes(struct.pack("<d", relation), "little"))

    # Observe each result immediately after its conversion to an integer.
    cutoffs = {
        0xABBA7C: arm.UC_ARM64_REG_X0, 0xABBAB0: arm.UC_ARM64_REG_X0,
        0xABBAF4: arm.UC_ARM64_REG_X0, 0xABBB28: arm.UC_ARM64_REG_X0,
        0xABBB5C: arm.UC_ARM64_REG_X0, 0xABBB90: arm.UC_ARM64_REG_X2,
    }
    values = []

    def observe(machine, address, size, extra):
        if address in cutoffs:
            values.append(machine.reg_read(cutoffs[address]))

    cpu.hook_add(UC_HOOK_CODE, observe)
    cpu.emu_start(0xABBA30, 0xABBBA0, count=200)
    if len(values) != len(cutoffs):
        raise RuntimeError("Replay did not reach every captured rounding instruction.")
    cpu.reg_write(arm.UC_ARM64_REG_X3, values[-1])
    cpu.emu_start(0xABBBD8, 0xABBBE8, count=4)
    return tuple(values), cpu.reg_read(arm.UC_ARM64_REG_X4)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("apk", type=Path)
    args = parser.parse_args()
    code = read_code(args.apk)
    cases = [
        ((35, 234, 124), dict(boost=40), (57, 57, 79, 79, 79, 79), 67),
        ((35, 234, 124), dict(boost=40, reduction=10), (57, 57, 79, 79, 79, 72), 61),
        ((35, 234, 124), dict(boost=80, reduction=10), (57, 57, 102, 102, 102, 92), 78),
        ((35, 234, 124), dict(boost=40, reduction=10, critical=2), (114, 114, 159, 159, 159, 144), 122),
        ((35, 234, 124), dict(stab=1.5, critical=1.3, relation=2, attack_trait=1.08, boost=40,
                              independent=1.25, defense_trait=.90, reduction=10), (224, 241, 337, 421, 378, 341), 290),
        ((90, 325, 270), {}, (92, 92, 92, 92, 92, 92), 78),
        ((35, 600, 180), dict(reduction=45), (100, 100, 100, 100, 100, 56), 47),
    ]
    for stats, modifiers, expected, minimum in cases:
        actual = replay(code, *stats, **modifiers)
        if actual != (expected, minimum):
            raise AssertionError((stats, modifiers, actual, (expected, minimum)))
        print(f"{stats} {modifiers} -> {actual[0]}, red {minimum}-{expected[-1]}")


if __name__ == "__main__":
    main()
