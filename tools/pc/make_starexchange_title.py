import io, struct
import numpy as np
from PIL import Image, ImageDraw, ImageFont

ORIG_PNG = r"C:\Users\Администратор\.gemini\antigravity\brain\fe138566-ec40-4ea7-a7de-29e6f4fe24c0\scratch\android_port\StarExchangeTitle_orig.png"
PC_PNG = r"C:\Users\Администратор\.gemini\antigravity\brain\fe138566-ec40-4ea7-a7de-29e6f4fe24c0\scratch\android_port\StarExchangeTitle_pc.png"
OUT_PNG = r"C:\Users\Администратор\.gemini\antigravity\brain\fe138566-ec40-4ea7-a7de-29e6f4fe24c0\scratch\android_port\StarExchangeTitle_fixed.png"
PC_RU_PCK = r"C:\Users\Администратор\Desktop\Новая папка (2)\RU_0.34_work\game_0.34_RU\植物大战僵尸杂交版发布版0.34.0.Csharp.pck"

with open(PC_RU_PCK, "rb") as f:
    hdr = f.read(112)
    fbase, dbase = struct.unpack("<QQ", hdr[24:40])
    f.seek(dbase)
    cnt = struct.unpack("<I", f.read(4))[0]
    ttf_bytes = None
    for _ in range(cnt):
        pl = struct.unpack("<I", f.read(4))[0]
        p = f.read(pl).rstrip(b"\x00").decode("utf-8")
        off, sz = struct.unpack("<QQ", f.read(16))
        f.seek(20, 1)
        if p == "Asset/Font/BrianneTod.ttf":
            f.seek(fbase + off)
            ttf_bytes = f.read(sz)
            break

im_orig = Image.open(ORIG_PNG).convert("RGBA")
im_pc = Image.open(PC_PNG).convert("RGBA")
arr = np.array(im_orig).copy()
pc_arr = np.array(im_pc)
w, h = im_orig.size  # 762x152

# Top bright rim y for arch curvature
top_y = []
for x in range(140, 625):
    ys = [y for y in range(0, 60) if arr[y, x, 3] > 200 and int(arr[y, x, 0]) > 200 and int(arr[y, x, 1]) > 160]
    top_y.append(ys[0] if ys else None)

# 3 clean reference slices along the ribbon: left (175), center gap in pc_arr (410 has empty gold!), right (585)
# Verify clean col in pc_arr near middle gap (~x=395..420)
lx, mx, rx = 175, 405, 585
lt = top_y[lx - 140]
mt = top_y[mx - 140]
rt = top_y[rx - 140]

for x in range(175, 586):
    tx = top_y[x - 140]
    if tx is None:
        continue
    if x <= mx:
        t = (x - lx) / (mx - lx)
        a_x, a_t, a_buf = lx, lt, arr
        b_x, b_t, b_buf = mx, mt, pc_arr
    else:
        t = (x - mx) / (rx - mx)
        a_x, a_t, a_buf = mx, mt, pc_arr
        b_x, b_t, b_buf = rx, rt, arr
    for y in range(20, 118):
        if arr[y, x, 3] > 200 and (y > tx + 4) and (y < tx + 86):
            ya = max(0, min(h - 1, y - (tx - a_t)))
            yb = max(0, min(h - 1, y - (tx - b_t)))
            c = (1.0 - t) * a_buf[ya, a_x, :3].astype(np.float32) + t * b_buf[yb, b_x, :3].astype(np.float32)
            arr[y, x, :3] = np.clip(c, 0, 255).astype(np.uint8)

clean_im = Image.fromarray(arr, "RGBA")

font = ImageFont.truetype(io.BytesIO(ttf_bytes), 36)
text = "ЗВЕЗДНЫЙ ОБМЕННИК"

txt_layer = Image.new("RGBA", (w, h), (0, 0, 0, 0))
d = ImageDraw.Draw(txt_layer)
tw = d.textlength(text, font=font) - 4
cur_x = (w - tw) / 2.0
for idx_c, ch in enumerate(text):
    cw = d.textlength(ch, font=font)
    mid_x = int(min(620, max(140, cur_x + cw * 0.5)))
    ty = top_y[mid_x - 140] or 18
    cy = ty + 27
    for dx, dy in [(-2,-2),(0,-2),(2,-2),(-2,0),(2,0),(-2,2),(0,2),(2,2),(-1,3),(1,3),(2,3)]:
        d.text((cur_x + dx, cy + dy), ch, font=font, fill=(58, 42, 0, 255))
    d.text((cur_x, cy), ch, font=font, fill=(255, 165, 18, 255))
    cur_x += cw - (4 if ch == "Д" else 0)

out = Image.alpha_composite(clean_im, txt_layer)
out.save(OUT_PNG)
print("Saved StarExchangeTitle_fixed.png")
