# KAVS Painted Materials — Candidate Set 01

This branch records the deterministic generator and the validation manifest for one candidate Albedo per requested material. The seven 1024×1024 RGB PNGs and the comparative preview sheet are delivered separately in `KAVS_Painted_Materials_01.zip`; their exact SHA-256 hashes and seam metrics are recorded in `material_report.json`.

The set contains granite, limestone, coastal sand, brighter grass, moderately darker grass, underwater sand, and dry soil. All use the original KAVS soft hand-painted language: flattened irregular dabs, short brush strokes, restrained transitions, and fine grain.

These are review candidates only. The five accepted production textures, Unity scenes, Terrain layers, material assignments, scripts, and import settings are untouched. Nothing from this set is integrated into the game.

## Restore the generator source

The Python source is stored in gzip/Base64 form to match the repository's existing material-generator source packaging. From this directory:

```bash
base64 --decode generate_kavs_painted_materials.py.gz.b64 | gzip -dc > generate_kavs_painted_materials.py
python -m py_compile generate_kavs_painted_materials.py
```
