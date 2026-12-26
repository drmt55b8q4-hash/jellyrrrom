#!/usr/bin/env python3
"""
Erzeugt die Test-ROMs nach test/roms. Es sind keine fremden Spiele, sondern ein selbst
geschriebenes NES-Programm (41 Befehle), das den Bildschirm grün färbt:
  NES/Testbild (Jellyrrrom).nes   – lose Datei
  NES/Zip-Test (Jellyrrrom).zip   – dasselbe als Archiv mit Cover, Symbol und Textdatei
"""
import os
import struct
import zipfile
import zlib

root = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "test", "roms", "NES")
os.makedirs(root, exist_ok=True)

code = bytes([
    0x78, 0xD8, 0xA2, 0xFF, 0x9A,                    # SEI; CLD; LDX #$FF; TXS
    0xA2, 0x00, 0x8E, 0x00, 0x20, 0x8E, 0x01, 0x20,  # LDX #0; STX $2000; STX $2001
    0x2C, 0x02, 0x20, 0x10, 0xFB,                    # auf den Bildwechsel warten
    0x2C, 0x02, 0x20, 0x10, 0xFB,                    # und noch einmal
    0xA9, 0x3F, 0x8D, 0x06, 0x20,                    # LDA #$3F; STA $2006
    0xA9, 0x00, 0x8D, 0x06, 0x20,                    # LDA #$00; STA $2006
    0xA9, 0x2A, 0x8D, 0x07, 0x20,                    # LDA #$2A (grün); STA $2007
    0xA9, 0x00, 0x8D, 0x06, 0x20, 0x8D, 0x06, 0x20,  # Adresse zurücksetzen
])
loop = 0xC000 + len(code)
code += bytes([0x4C, loop & 0xFF, loop >> 8])        # JMP auf sich selbst
rti = 0xC000 + len(code)
code += bytes([0x40])                                # RTI
prg = bytearray(code.ljust(0x4000, b"\xFF"))
prg[0x3FFA:0x4000] = bytes([rti & 0xFF, rti >> 8, 0x00, 0xC0, rti & 0xFF, rti >> 8])
rom = b"NES\x1a" + bytes([1, 1, 0, 0]) + bytes(8) + bytes(prg) + bytes(0x2000)


def png(width, height, rgb):
    raw = b"".join(b"\x00" + bytes(rgb) * width for _ in range(height))

    def chunk(kind, data):
        return struct.pack(">I", len(data)) + kind + data + struct.pack(">I", zlib.crc32(kind + data))

    return (b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", width, height, 8, 2, 0, 0, 0))
            + chunk(b"IDAT", zlib.compress(raw)) + chunk(b"IEND", b""))


with open(os.path.join(root, "Testbild (Jellyrrrom).nes"), "wb") as f:
    f.write(rom)

# Das Bild steht absichtlich vor dem Spiel: Der Emulator muss trotzdem das Spiel wählen.
with zipfile.ZipFile(os.path.join(root, "Zip-Test (Jellyrrrom).zip"), "w", zipfile.ZIP_DEFLATED) as z:
    z.writestr("cover.png", png(320, 240, (230, 120, 20)))
    z.writestr("icon.png", png(16, 16, (0, 0, 255)))
    z.writestr("liesmich.txt", "Test-Archiv: Cover, Spieldatei und Text.\n")
    z.writestr("Testbild.nes", rom)

print("Test-ROMs liegen in", root)
