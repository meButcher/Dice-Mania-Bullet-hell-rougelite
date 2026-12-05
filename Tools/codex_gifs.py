"""Turns the codex clip sheets (Assets/_Game/Resources/CodexClips/*.png, 5 x 4 frames of 192 x 120, recorded by the
CodexClipRecorder play-mode test) into looping GIFs in Builds/CodexGifs, for sharing. Needs Pillow.

    python Tools/codex_gifs.py [scale]
"""
import os
import sys

from PIL import Image

COLS, ROWS, W, H, FPS = 5, 4, 192, 120, 10


def main():
    root = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
    src = os.path.join(root, "Assets", "_Game", "Resources", "CodexClips")
    out = os.path.join(root, "Builds", "CodexGifs")
    scale = float(sys.argv[1]) if len(sys.argv) > 1 else 2.0
    os.makedirs(out, exist_ok=True)
    n = 0
    for name in sorted(os.listdir(src)):
        if not name.endswith(".png"):
            continue
        sheet = Image.open(os.path.join(src, name)).convert("RGB")
        frames = []
        for f in range(COLS * ROWS):
            c, r = f % COLS, f // COLS
            fr = sheet.crop((c * W, r * H, c * W + W, r * H + H))
            if scale != 1:
                fr = fr.resize((int(W * scale), int(H * scale)), Image.LANCZOS)
            frames.append(fr.convert("P", palette=Image.ADAPTIVE, colors=128))
        frames[0].save(os.path.join(out, name[:-4] + ".gif"), save_all=True, append_images=frames[1:],
                       duration=int(1000 / FPS), loop=0, optimize=True)
        n += 1
    print(f"{n} GIFs in {out}")


if __name__ == "__main__":
    main()
