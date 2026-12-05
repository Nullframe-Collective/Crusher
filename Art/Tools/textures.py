import os, sys
import numpy as np
from PIL import Image

Image.MAX_IMAGE_PIXELS = None
frost_dir, raw_dir, out_dir = sys.argv[1:4]
os.makedirs(out_dir, exist_ok=True)
SETS = ["Skora", "Rekojesc_1", "Rekojesc_2", "Czacha_1_LP", "Czacha_2_LP", "Miecz_1", "Miecz_2", "Miecz_3"]


def load(path, mode):
    return Image.open(path).convert(mode)


def save(img, name, size):
    img.resize((size, size), Image.LANCZOS).save(os.path.join(out_dir, name))


for s in SETS:
    base = "Frostmourne_Miecz_LP_" + s
    size = 2048 if s.startswith("Miecz") else 1024
    save(load(os.path.join(frost_dir, base + "_BaseColor.png"), "RGB"), "frost_%s_albedo.png" % s, size)
    save(load(os.path.join(frost_dir, base + "_Normal.png"), "RGB"), "frost_%s_normal.png" % s, 1024)
    metal = np.asarray(load(os.path.join(frost_dir, base + "_Metallic.png"), "L").resize((1024, 1024), Image.LANCZOS))
    rough = np.asarray(load(os.path.join(frost_dir, base + "_Roughness.png"), "L").resize((1024, 1024), Image.LANCZOS))
    ms = np.stack([metal, metal, metal, 255 - rough], -1).astype(np.uint8)
    Image.fromarray(ms, "RGBA").save(os.path.join(out_dir, "frost_%s_ms.png" % s))
    print("sword", s)

save(load(os.path.join(frost_dir, "Emission.png"), "RGB"), "frost_Miecz_1_emission.png", 1024)

save(load(os.path.join(raw_dir, "helmet_baseColor.png"), "RGB"), "helmet_albedo.png", 2048)
save(load(os.path.join(raw_dir, "helmet_normal.png"), "RGB"), "helmet_normal.png", 2048)
mr = np.asarray(load(os.path.join(raw_dir, "helmet_metallicRoughness.png"), "RGB").resize((2048, 2048), Image.LANCZOS))
ms = np.stack([mr[..., 2], mr[..., 2], mr[..., 2], 255 - mr[..., 1]], -1).astype(np.uint8)
Image.fromarray(ms, "RGBA").save(os.path.join(out_dir, "helmet_ms.png"))
print("helmet")
