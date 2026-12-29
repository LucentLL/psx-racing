"""UPTOWN KIT, the four columns of R4 (uptown4 12-29): Codex drew four of the facade atlas's columns again for Charlotte_PC146_Uptown_R4 -
tan brick 9, brick flats 11, lofts 13, the brown block 14. They are for Uptown's own walls only (LAB "UPTOWN LOOK"; UptownDistrict.cginc,
CLT_R4), so they go into the Uptown wall arrays, in the four slices no wall wore (the first art of the same columns): no array gets
longer, nothing is loaded with the look off, and the plain facade arrays (tools/street5-kit.ps1) stay as they are.

  python tools/uptown_kit_r4.py -art <the package's HD folder> [-from <kit>] [-kit <new kit>]

It copies the kit and rewrites slices 15, 17, 19, 20 of Colour (sRGB), Normal and Surface (roughness, occlusion, glass), and marks Colour's
unused third wrap mode (m_WrapW 1): that is how the game knows that the four are in (UptownWear.Say), and an older kit keeps today's walls.
Then: powershell -File tools\\uptown-kit.ps1 -Dest <project>. Needs numpy and Pillow. The kit is private art: never into this repository."""
import argparse, io, os, shutil, struct, sys
import numpy as np
from PIL import Image
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from uptown_kit_tune import bc7, half, lin, srgb

SLICE = {9: 15, 11: 17, 13: 19, 14: 20}   # the atlas column -> its slice (UptownFacades' order: the nine towers, the silver wall, columns 3-6 and 8-15)

def head(path):
    with open(path, "rb") as f: b = f.read(6000)
    g = lambda k: int(b.split(k + b": ")[1].split(b"\n")[0]); return g(b"m_Width"), g(b"m_Height"), g(b"m_Depth"), g(b"m_MipCount"), g(b"m_DataSize"), b.index(b"_typelessdata: ") + 15, b.index(b"m_WrapW: ") + 9

def bc5(img8):            # HxWx2 or 3 uint8 -> BC5, the normal array's format: red, then green, each eight steps between its least and most
    H, W = img8.shape[:2]; img8 = np.pad(img8, ((0, max(4, H) - H), (0, max(4, W) - W), (0, 0)), "edge"); H, W = img8.shape[:2]; out = []
    for ch in (0, 1):
        b = img8[..., ch].reshape(H // 4, 4, W // 4, 4).transpose(0, 2, 1, 3).reshape(-1, 16).astype(float); a, z = b.max(1), b.min(1)
        k = np.round((a[:, None] - b) / np.maximum(a - z, 1)[:, None] * 7).astype(int); ix = np.where(k == 0, 0, np.where(k == 7, 1, k + 1)); ix[a == z] = 0
        v = a.astype(np.uint64) | z.astype(np.uint64) << np.uint64(8)
        for i in range(16): v |= ix[:, i].astype(np.uint64) << np.uint64(16 + 3 * i)
        out.append(v)
    return np.stack(out, 1).astype("<u8").tobytes()

def undo(data, w, h, fmt):   # BC7 or BC5 -> RGB through Pillow's DDS reader
    hd = struct.pack("<4s7I44x", b"DDS ", 124, 0x81007, h, w, len(data), 0, 1) + struct.pack("<2I4s5I", 32, 4, b"DX10", 0, 0, 0, 0, 0) + struct.pack("<5I", 0x1000, 0, 0, 0, 0) + struct.pack("<5I", fmt, 3, 0, 1, 0)
    return np.asarray(Image.open(io.BytesIO(hd + data)).convert("RGB"))

def pic(path, mode, W, H):
    a = np.asarray(Image.open(path).convert(mode)).astype(float) / 255
    if a.shape[:2] != (H, W): sys.exit(f"FAILED {path} is {a.shape[1]} x {a.shape[0]}, not {W} x {H}")
    return a

if __name__ == "__main__":
    ap = argparse.ArgumentParser(); ap.add_argument("-art", required=True); ap.add_argument("-from", dest="old", default=r"D:\Claude Code\uptownkit_tuned"); ap.add_argument("-kit", default=r"D:\Claude Code\uptownkit_r4"); ap.add_argument("-check", action="store_true"); a = ap.parse_args()
    if not a.check:
        os.makedirs(a.kit, exist_ok=True)
        for f in os.listdir(a.old): shutil.copy2(os.path.join(a.old, f), os.path.join(a.kit, f))
    for name in ("Colour", "Normal", "Surface"):
        p = os.path.join(a.kit, name + ".asset"); W, H, D, M, size, at, wrap = head(p); each = size // D; assert D == 22 and size % D == 0
        for col, k in SLICE.items():
            stem = os.path.join(a.art, "city_facade_c%02d_overhaul1_hd" % col)
            if name == "Colour": l = lin(pic(stem + ".png", "RGB", W, H)); enc = srgb
            elif name == "Normal": l = pic(stem + "_normal.png", "RGB", W, H); enc = lambda x: x
            else: l = np.stack([pic(stem + s + ".png", "L", W, H) for s in ("_rough", "_ao", "_glass")], -1); enc = lambda x: x
            want = enc(l) * 255
            if not a.check:
                data, m = b"", l
                for i in range(M):
                    q = np.round(enc(m[::-1]) * 255).clip(0, 255).astype(np.uint8); data += bc5(q) if name == "Normal" else bc7(q)[0]
                    if i < M - 1: m = half(m)
                assert len(data) == each, (len(data), each)
                with open(p, "r+b") as f: f.seek(at + 2 * k * each); f.write(data.hex().encode())
            with open(p, "rb") as f: f.seek(at + 2 * k * each); now = bytes.fromhex(f.read(2 * W * H).decode())
            n = 2 if name == "Normal" else 3; back = undo(now, W, H, 83 if n == 2 else 98)[::-1].astype(float); print(f"{name} slice {k} (column {col}): {np.sqrt(((back - want)[..., :n] ** 2).mean()):.2f} of 255 off the picture", flush=True)
        if name == "Colour" and not a.check:
            with open(p, "r+b") as f: f.seek(wrap); assert f.read(1) == b"0"; f.seek(wrap); f.write(b"1")
    print("OK the kit with R4's four columns:", a.kit)
