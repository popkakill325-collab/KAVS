# KAVS Painted Material Seed Batch

This branch combines the approved seven-material painted set with the GitHub-hosted generation workflow.

## Approved recipes

- Granite — base seed 23008
- Limestone — base seed 23009
- Coastal sand — base seed 22006
- Bright grass — base seed 25007
- Dark grass — base seed 25008
- Underwater sand — base seed 28008 (approved cool blue-grey tint)
- Dry soil — base seed 21007

The batch generates ten Albedo candidates per material. Candidate 01 uses the approved base seed; the next nine use consecutive seeds. The six other approved palettes are unchanged.

## Run

Open GitHub Actions → **Generate KAVS Painted Material Seeds** → **Run workflow**. Choose 1024 px for review; 512 and 2048 are also available.

The workflow validates 70 RGB PNGs, creates a 10-seed contact sheet for each material, and a combined 7×10 overview. It uploads one ZIP artifact with a 30-day retention period.

Generated PNG files are artifacts only. The workflow does not commit textures, modify Unity assets, or write to `main`.
