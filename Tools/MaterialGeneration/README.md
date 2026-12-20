# KAVS Material Generator (GitHub runner)

This tool generates Albedo textures on a GitHub-hosted Linux runner. It does not modify Unity assets and does not commit generated PNG files to the repository. Results are published as a downloadable GitHub Actions artifact ZIP.

## Run it

1. Merge the setup PR into the default branch.
2. Open the repository's **Actions** tab.
3. Select **Generate KAVS Material Textures**.
4. Click **Run workflow**.
5. Choose materials, texture size, number of variants, and the starting seed.
6. When the run finishes, download the `KAVS-Materials-...` artifact from the run summary.

A smoke run is configured for pushes to the setup branch `tools/material-generation-ci`. Normal generation is started manually from the Actions tab after this workflow is merged into the default branch.

## Inputs

- `materials`: `all` or a comma-separated list: `grass,soil,flowering_grass,sand,rock`.
- `variants`: number of seed sets (1, 2, 4, or 8).
- `size`: 512, 1024, or 2048 pixels. Default: 1024.
- `seed_start`: base seed. Default: 3.

For each variant `i` (starting at zero), the per-material seeds are:

- Grass: `seed_start + i`
- Soil: `seed_start + i + 8`
- Sand: `seed_start + i + 18`
- Rock: `seed_start + i + 28`
- Flowering Grass layout: `seed_start + i + 38`

With the default `seed_start=3`, the first variant uses the established default seeds (Grass 3, Soil 11, Sand 21, Rock 31, Flowering Grass 41).

## Output layout in the artifact

```text
KAVS_Materials/
  variant_01_base_3/
    materials/<material>/*.png
    materials/material_report.json
    previews/*_tile3x3.png
    previews/KAVS_materials_contact_sheet.png
  variant_02_base_4/
  ...
  kavs_materials.py
  requirements.txt
  README.md
```

Each texture is RGB Albedo PNG. The archive also contains the exact generator source, pinned requirements and this README. Unity should generate mipmaps during texture import; separate hand-authored mip PNGs are not required for normal Terrain texturing.

## Local run

The repository stores the generator gzip-compressed and Base64-encoded to keep the Git text path portable:

```bash
python -m pip install -r Tools/MaterialGeneration/requirements.txt
base64 --decode Tools/MaterialGeneration/kavs_materials.py.gz.b64 | gzip -dc > kavs_materials.py
python kavs_materials.py --verify
python kavs_materials.py all --size 1024 --report --out ./materials
```

Numba is installed on the runner to accelerate dab rasterization. Grass_v1 uses its frozen reference rasterizer and is checked before every batch.
