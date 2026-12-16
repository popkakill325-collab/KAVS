using UnityEngine;

namespace LowPolyLand
{
    /// <summary>Готовые стили мира. Seed не трогают.</summary>
    public static class TerrainPresets
    {
        public static readonly string[] Names = { "Майнкрафт", "Равнины", "Горы", "Острова", "Каньоны", "Пустыня" };

        public static void Apply(InfiniteLowPolyTerrain g, int index)
        {
            var s = new TerrainNoise();
            var p = new TerrainPalette();
            float trees = 0.8f, rocks = 0.6f;

            switch (index)
            {
                case 1: // Равнины
                    s.landAmount = 0.2f; s.mountainAmount = -0.5f; s.hillHeight = 9f; s.plainsRoll = 1.8f;
                    s.mountainHeight = 60f; s.riverWidthScale = 1.3f;
                    trees = 0.55f; rocks = 0.3f;
                    break;
                case 2: // Горы
                    s.landAmount = 0.15f; s.mountainAmount = 0.45f; s.hillHeight = 30f; s.mountainHeight = 170f;
                    p.rockFrom = 80f; p.snowFrom = 115f;
                    rocks = 1f;
                    break;
                case 3: // Острова
                    s.continentSize = 1500f; s.landAmount = -0.12f; s.oceanDepth = 40f; s.mountainAmount = 0.1f;
                    s.mountainHeight = 80f; s.warp = 0.5f; s.riverDensity = 0.3f;
                    p.sandWidth = 2.5f;
                    trees = 0.9f;
                    break;
                case 4: // Каньоны
                    s.mountainAmount = 0.3f; s.hillHeight = 34f; s.mountainHeight = 90f;
                    s.terraceStep = 6f; s.terraceStrength = 0.9f; s.warp = 0.6f;
                    p.sand = new Color(0.90f, 0.72f, 0.48f); p.dirt = new Color(0.58f, 0.38f, 0.24f);
                    p.grassDry = new Color(0.82f, 0.56f, 0.32f); p.grass = new Color(0.80f, 0.52f, 0.30f);
                    p.forest = new Color(0.66f, 0.40f, 0.27f); p.rock = new Color(0.56f, 0.36f, 0.28f);
                    p.snow = new Color(0.95f, 0.85f, 0.70f);
                    p.rockSlope = 0.5f; p.rockFrom = 100f; p.snowFrom = 999f;
                    trees = 0.12f; rocks = 0.9f;
                    break;
                case 5: // Пустыня
                    s.terrainScale = 110f; s.octaves = 3; s.gain = 0.4f; s.hillHeight = 24f; s.plainsRoll = 6f;
                    s.mountainAmount = -0.6f; s.mountainHeight = 40f; s.rivers = false; s.warp = 0.8f;
                    p.sand = new Color(0.96f, 0.84f, 0.58f); p.dirt = new Color(0.78f, 0.62f, 0.40f);
                    p.grassDry = new Color(0.93f, 0.78f, 0.50f); p.grass = new Color(0.93f, 0.78f, 0.50f);
                    p.forest = new Color(0.86f, 0.68f, 0.42f); p.rock = new Color(0.62f, 0.46f, 0.34f);
                    p.snow = new Color(0.97f, 0.90f, 0.75f);
                    p.sandWidth = 0.5f; p.rockSlope = 0.35f;
                    trees = 0.05f; rocks = 0.7f;
                    break;
                default: // Майнкрафт
                    break;
            }

            g.shape = s;
            g.palette = p;
            g.treeDensity = trees;
            g.rockDensity = rocks;
        }
    }
}
