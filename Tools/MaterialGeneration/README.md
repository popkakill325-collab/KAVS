# KAVS Painted Material Candidate Generator

This directory preserves a reproducible generator and GitHub Actions workflow for a historical seven-recipe material candidate set. These recipes are review/tooling inputs only; they are not the current runtime Terrain material set.

The current five-layer runtime material order and Unity assignments are documented in [Terrain Materials](../../Documentation/Terrain/TERRAIN_MATERIALS.md).

## Archived candidate recipes

- Granite — base seed 23008
- Limestone — base seed 23009
- Coastal sand — base seed 22006
- Bright grass — base seed 25007
- Dark grass — base seed 25008
- Underwater sand — base seed 28008
- Dry soil — base seed 21007

The workflow generates ten Albedo candidates per archived recipe. Candidate 01 uses the listed seed; the next nine use consecutive seeds. The output is a review artifact and is never imported or assigned to Unity automatically.

## Run

Open GitHub Actions → **Generate KAVS Painted Material Seeds** → **Run workflow**. The workflow can also run on `main` when its generator, recipe, requirements or workflow files change. Choose 1024 px for review; 512 and 2048 are also available.

The workflow validates 70 RGB PNGs, creates a 10-seed contact sheet for each recipe, and a combined 7×10 overview. It uploads one ZIP artifact with a 30-day retention period.

Generated PNG files are artifacts only. The workflow does not commit textures, modify Unity assets, or change the runtime material assignments.
