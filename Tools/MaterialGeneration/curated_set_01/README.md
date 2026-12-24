# KAVS Painted Materials — Candidate Set 01

This folder stores the deterministic generator and validation manifest for one historical candidate Albedo per recipe. The seven 1024×1024 RGB PNGs and comparative preview sheet are delivered as a separate review ZIP; their exact SHA-256 hashes and seam metrics are recorded in `material_report.json`.

The set contains granite, limestone, coastal sand, bright grass, dark grass, underwater sand, and dry soil. All use the original KAVS soft hand-painted language: flattened irregular dabs, short brush strokes, restrained transitions, and fine grain.

These are review candidates only. They are not the current production Terrain materials and are not imported or assigned to Unity. The runtime set and its fixed five-layer order are documented in `../../../Documentation/Terrain/TERRAIN_MATERIALS.md`.

## Restore the generator source

The Python source is stored in gzip/Base64 form to match the repository's existing material-generator source packaging. From this directory:

```bash
base64 --decode generate_kavs_painted_materials.py.gz.b64 | gzip -dc > generate_kavs_painted_materials.py
python -m py_compile generate_kavs_painted_materials.py
```
