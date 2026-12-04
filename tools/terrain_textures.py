"""Pack NoorMaterial hand-painted ground sets into the terrain's two Texture2DArray strips.

Usage: python tools/terrain_textures.py [source_dir]
Writes assets/textures/terrain/terrain_albedo_array.png (RGB albedo + height in A) and
terrain_normal_array.png (OpenGL normals), six 1024 px slices stacked vertically.
The slice order must match shaders/terrain.gdshader and assets/textures/terrain/LAYERS.md.
"""
import os
import sys

import numpy as np
from PIL import Image

SRC = sys.argv[1] if len(sys.argv) > 1 else "F:/Codex/WW_Textures/HandPainted/"
OUT = os.path.join(os.path.dirname(__file__), "..", "assets", "textures", "terrain")
LAYERS = ["ground_11_moss", "ground_07_forest_floor", "ground_02_dirt", "cliff_01_general_rock",
          "ground_05_river_bed", "ground_13_snow"]
S = 1024

alb = Image.new("RGBA", (S, S * len(LAYERS)))
nrm = Image.new("RGB", (S, S * len(LAYERS)))
for i, name in enumerate(LAYERS):
    a = Image.open(os.path.join(SRC, name + "_albedo.png")).convert("RGB").resize((S, S), Image.LANCZOS)
    h = np.array(Image.open(os.path.join(SRC, name + "_height.png"))).astype(np.float64)
    h = (h - h.min()) / max(1, h.max() - h.min()) * 255
    a.putalpha(Image.fromarray(h.astype(np.uint8)).resize((S, S)))
    alb.paste(a, (0, S * i))
    n = Image.open(os.path.join(SRC, name + "_normal.png")).convert("RGB").resize((S, S), Image.LANCZOS)
    nrm.paste(n, (0, S * i))
alb.save(os.path.join(OUT, "terrain_albedo_array.png"), optimize=True)
nrm.save(os.path.join(OUT, "terrain_normal_array.png"), optimize=True)
print("wrote", OUT)
