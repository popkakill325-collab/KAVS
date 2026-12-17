using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using LowPolyLand;
using StarterAssets;

/// <summary>
/// Editor-only search tool for finding attractive, buildable coastal locations
/// for the KAVS main-menu background. It evaluates the real terrain noise
/// function and never modifies the scene until the user applies a result.
/// </summary>
public sealed class KavsMenuLocationScoutWindow : EditorWindow
{
    [Serializable]
    private sealed class Candidate
    {
        public int seed;
        public float x;
        public float z;
        public float terrainHeight;
        public float slope;
        public float coastDistance;
        public float oceanCoverage;
        public float yaw;
        public float score;
        public float cameraGroundHeight;

        public Vector3 Anchor => new Vector3(x, terrainHeight, z);

        public Vector3 SuggestedCameraPosition
        {
            get
            {
                Vector3 forward = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
                Vector3 flat = Anchor - forward * 22f;
                return new Vector3(flat.x, cameraGroundHeight + 6f, flat.z);
            }
        }

        public Vector3 SuggestedLookAt
        {
            get
            {
                Vector3 forward = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
                return Anchor + forward * 38f + Vector3.up * 2f;
            }
        }
    }

    private static readonly Vector2[] Directions =
    {
        new Vector2(0f, 1f),
        new Vector2(0.7071068f, 0.7071068f),
        new Vector2(1f, 0f),
        new Vector2(0.7071068f, -0.7071068f),
        new Vector2(0f, -1f),
        new Vector2(-0.7071068f, -0.7071068f),
        new Vector2(-1f, 0f),
        new Vector2(-0.7071068f, 0.7071068f)
    };

    private static readonly float[] CoastProbeDistances = { 24f, 40f, 64f, 96f, 144f, 192f };
    private static readonly float[] ViewProbeOffsets = { 0f, 48f, 96f };
    private const float MaxSlope = 0.24f;
    private const int SamplesPerEditorTick = 192;

    [SerializeField] private int firstSeed = 1000;
    [SerializeField] private int seedCount = 64;
    [SerializeField] private float searchRadius = 2048f;
    [SerializeField] private float gridSpacing = 96f;
    [SerializeField] private float minimumLandHeight = 2f;
    [SerializeField] private float maximumLandHeight = 22f;
    [SerializeField] private int resultLimit = 12;

    private readonly List<Candidate> results = new List<Candidate>();
    private InfiniteLowPolyTerrain terrain;
    private bool searching;
    private int currentSeedIndex;
    private int currentGridX;
    private int currentGridZ;
    private int gridCount;
    private int processedSamples;
    private int totalSamples;
    private NoiseParams currentNoise;
    private int activeSeed;
    private float waterLevel;

    [MenuItem("Tools/KAVS/Menu Location Scout")]
    private static void Open()
    {
        KavsMenuLocationScoutWindow window = GetWindow<KavsMenuLocationScoutWindow>();
        window.titleContent = new GUIContent("KAVS Location Scout");
        window.minSize = new Vector2(470f, 460f);
        window.Show();
    }

    private void OnEnable()
    {
        terrain = FindFirstObjectByType<InfiniteLowPolyTerrain>();
    }

    private void OnDisable()
    {
        StopSearch();
    }

    private void OnGUI()
    {
        EditorGUILayout.LabelField("KAVS · Menu Location Scout", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox(
            "Перебирает seed и координаты по реальной функции LowPolyNoise. " +
            "Ищет ровную площадку на суше с открытым видом к воде. Сцена не меняется, пока не нажать Apply.",
            MessageType.Info);

        terrain = (InfiniteLowPolyTerrain)EditorGUILayout.ObjectField(
            "World Generator", terrain, typeof(InfiniteLowPolyTerrain), true);

        if (terrain == null)
        {
            EditorGUILayout.HelpBox(
                "Открой SampleScene.unity, чтобы инструмент нашёл World Generator.",
                MessageType.Warning);
            return;
        }

        EditorGUILayout.Space(4f);
        EditorGUILayout.LabelField("Search", EditorStyles.boldLabel);
        using (new EditorGUI.DisabledScope(searching))
        {
            firstSeed = EditorGUILayout.IntField("First seed", firstSeed);
            seedCount = EditorGUILayout.IntSlider("Seeds to test", seedCount, 8, 512);
            searchRadius = EditorGUILayout.Slider("Radius around (0,0)", searchRadius, 512f, 8192f);
            gridSpacing = EditorGUILayout.Slider("Sample spacing", gridSpacing, 48f, 192f);
            minimumLandHeight = EditorGUILayout.Slider(
                "Min height above sea", minimumLandHeight, 0.5f, 12f);
            maximumLandHeight = EditorGUILayout.Slider(
                "Max height above sea", maximumLandHeight, 8f, 48f);
            resultLimit = EditorGUILayout.IntSlider("Results", resultLimit, 4, 24);

            if (GUILayout.Button("Find coastal locations", GUILayout.Height(30f)))
                StartSearch();
        }

        if (searching)
        {
            float progress = totalSamples > 0 ? (float)processedSamples / totalSamples : 0f;
            EditorGUILayout.Space(6f);
            EditorGUILayout.LabelField(
                $"Scanning seed {activeSeed} · {processedSamples:N0}/{totalSamples:N0} samples");
            Rect rect = GUILayoutUtility.GetRect(1f, 18f);
            EditorGUI.ProgressBar(rect, progress, $"{progress:P0}");
            if (GUILayout.Button("Cancel search"))
                StopSearch();
        }

        EditorGUILayout.Space(8f);
        EditorGUILayout.LabelField($"Candidates ({results.Count})", EditorStyles.boldLabel);

        if (results.Count == 0 && !searching)
            EditorGUILayout.HelpBox("Пока нет результатов. Запусти поиск.", MessageType.None);

        for (int i = 0; i < results.Count; i++)
            DrawCandidate(i, results[i]);
    }

    private void DrawCandidate(int index, Candidate candidate)
    {
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        EditorGUILayout.LabelField(
            $"#{index + 1}  ·  Score {candidate.score:0.0}/100  ·  Seed {candidate.seed}",
            EditorStyles.boldLabel);
        EditorGUILayout.LabelField(
            $"Площадка: ({candidate.x:0}, {candidate.terrainHeight:0.0}, {candidate.z:0})");
        EditorGUILayout.LabelField(
            $"Наклон: {candidate.slope:0.000}  ·  До воды: {candidate.coastDistance:0} м  ·  Вода в секторе: {candidate.oceanCoverage:P0}");
        EditorGUILayout.LabelField(
            $"Yaw: {candidate.yaw:0.0}°  ·  FOV: 56°");
        EditorGUILayout.LabelField(
            $"Camera: {Format(candidate.SuggestedCameraPosition)}");
        EditorGUILayout.LabelField(
            $"Look At: {Format(candidate.SuggestedLookAt)}");

        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("Apply to scene"))
            ApplyCandidate(candidate);
        if (GUILayout.Button("Copy values"))
            CopyCandidate(candidate);
        EditorGUILayout.EndHorizontal();
        EditorGUILayout.EndVertical();
    }

    private void StartSearch()
    {
        if (terrain == null)
            return;

        StopSearch();
        results.Clear();

        seedCount = Mathf.Max(1, seedCount);
        gridSpacing = Mathf.Max(24f, gridSpacing);
        gridCount = Mathf.FloorToInt((searchRadius * 2f) / gridSpacing) + 1;
        totalSamples = gridCount * gridCount * seedCount;
        processedSamples = 0;
        currentSeedIndex = 0;
        currentGridX = 0;
        currentGridZ = 0;
        waterLevel = terrain.palette != null ? terrain.palette.waterLevel : 0f;
        searching = true;

        PrepareSeed();
        EditorApplication.update += SearchTick;
        Repaint();
    }

    private void StopSearch()
    {
        if (searching)
            EditorApplication.update -= SearchTick;
        searching = false;
    }

    private void PrepareSeed()
    {
        activeSeed = firstSeed + currentSeedIndex;
        currentNoise = terrain.shape.ToParams(activeSeed);
    }

    private void SearchTick()
    {
        if (!searching || terrain == null)
        {
            StopSearch();
            return;
        }

        int budget = SamplesPerEditorTick;
        while (budget-- > 0 && searching)
        {
            float x = -searchRadius + currentGridX * gridSpacing;
            float z = -searchRadius + currentGridZ * gridSpacing;
            EvaluateSample(x, z);
            processedSamples++;

            currentGridX++;
            if (currentGridX >= gridCount)
            {
                currentGridX = 0;
                currentGridZ++;
            }

            if (currentGridZ >= gridCount)
            {
                currentGridZ = 0;
                currentSeedIndex++;
                if (currentSeedIndex >= seedCount)
                {
                    FinishSearch();
                    break;
                }

                PrepareSeed();
            }
        }

        Repaint();
    }

    private void EvaluateSample(float x, float z)
    {
        float height = LowPolyNoise.Height(x, z, currentNoise);
        float aboveSea = height - waterLevel;
        if (aboveSea < minimumLandHeight || aboveSea > maximumLandHeight)
            return;

        const float gradientSample = 12f;
        float dx = (LowPolyNoise.Height(x + gradientSample, z, currentNoise) -
                    LowPolyNoise.Height(x - gradientSample, z, currentNoise)) / (gradientSample * 2f);
        float dz = (LowPolyNoise.Height(x, z + gradientSample, currentNoise) -
                    LowPolyNoise.Height(x, z - gradientSample, currentNoise)) / (gradientSample * 2f);
        float slope = Mathf.Sqrt(dx * dx + dz * dz);
        if (slope > MaxSlope)
            return;

        float flatScore = 30f * (1f - Mathf.Clamp01(slope / MaxSlope));
        float heightScore = 15f * Mathf.Exp(-Mathf.Abs(aboveSea - 5f) / 8f);
        float bestScore = -1f;
        float bestYaw = 0f;
        float bestCoastDistance = 0f;
        float bestCoverage = 0f;

        for (int directionIndex = 0; directionIndex < Directions.Length; directionIndex++)
        {
            Vector2 direction = Directions[directionIndex];
            float coastDistance = FindCoastDistance(x, z, direction);
            if (coastDistance <= 0f)
                continue;

            float coverage = EstimateOceanCoverage(x, z, direction, coastDistance);
            float coastScore = 25f * (1f - Mathf.Clamp01(Mathf.Abs(coastDistance - 72f) / 144f));
            float coverageScore = 25f * (1f - Mathf.Clamp01(Mathf.Abs(coverage - 0.58f) / 0.58f));
            float moisture = LowPolyNoise.Moisture(x, z, currentNoise);
            float vegetationScore = 5f * Mathf.Clamp01((moisture + 0.2f) / 1.1f);

            float total = flatScore + heightScore + coastScore + coverageScore + vegetationScore;
            if (total <= bestScore)
                continue;

            bestScore = total;
            bestYaw = Mathf.Atan2(direction.x, direction.y) * Mathf.Rad2Deg;
            bestCoastDistance = coastDistance;
            bestCoverage = coverage;
        }

        if (bestScore < 0f)
            return;

        Vector3 forwardDirection = Quaternion.Euler(0f, bestYaw, 0f) * Vector3.forward;
        float cameraGroundHeight = LowPolyNoise.Height(
            x - forwardDirection.x * 22f,
            z - forwardDirection.z * 22f,
            currentNoise);

        Candidate candidate = new Candidate
        {
            seed = activeSeed,
            x = x,
            z = z,
            terrainHeight = height,
            cameraGroundHeight = cameraGroundHeight,
            slope = slope,
            coastDistance = bestCoastDistance,
            oceanCoverage = bestCoverage,
            yaw = bestYaw,
            score = bestScore
        };

        AddCandidate(candidate);
    }

    private float FindCoastDistance(float x, float z, Vector2 direction)
    {
        for (int i = 0; i < CoastProbeDistances.Length; i++)
        {
            float distance = CoastProbeDistances[i];
            float sampleX = x + direction.x * distance;
            float sampleZ = z + direction.y * distance;
            float height = LowPolyNoise.Height(sampleX, sampleZ, currentNoise);
            if (height <= waterLevel + 0.25f)
                return distance;
        }

        return 0f;
    }

    private float EstimateOceanCoverage(float x, float z, Vector2 forward, float coastDistance)
    {
        int waterSamples = 0;
        int total = 0;

        for (int side = -1; side <= 1; side++)
        {
            float angle = side * 24f * Mathf.Deg2Rad;
            float sin = Mathf.Sin(angle);
            float cos = Mathf.Cos(angle);
            Vector2 ray = new Vector2(
                forward.x * cos + forward.y * sin,
                -forward.x * sin + forward.y * cos);

            for (int i = 0; i < ViewProbeOffsets.Length; i++)
            {
                float distance = coastDistance + ViewProbeOffsets[i];
                float height = LowPolyNoise.Height(
                    x + ray.x * distance,
                    z + ray.y * distance,
                    currentNoise);
                if (height <= waterLevel + 0.25f)
                    waterSamples++;
                total++;
            }
        }

        return total > 0 ? (float)waterSamples / total : 0f;
    }

    private void AddCandidate(Candidate candidate)
    {
        // Avoid returning a cluster of nearly identical points from the same seed.
        const float duplicateDistance = 180f;
        for (int i = 0; i < results.Count; i++)
        {
            Candidate existing = results[i];
            if (existing.seed != candidate.seed)
                continue;

            float dx = existing.x - candidate.x;
            float dz = existing.z - candidate.z;
            if (dx * dx + dz * dz > duplicateDistance * duplicateDistance)
                continue;

            if (candidate.score > existing.score)
                results[i] = candidate;
            SortAndTrim();
            return;
        }

        results.Add(candidate);
        SortAndTrim();
    }

    private void SortAndTrim()
    {
        results.Sort((a, b) => b.score.CompareTo(a.score));
        if (results.Count > resultLimit)
            results.RemoveRange(resultLimit, results.Count - resultLimit);
    }

    private void FinishSearch()
    {
        StopSearch();
        Repaint();
        Debug.Log(
            $"[KAVS Location Scout] Search complete. {results.Count} coastal candidates found " +
            $"from {seedCount} seeds and {totalSamples:N0} terrain samples.");
    }

    private void ApplyCandidate(Candidate candidate)
    {
        if (terrain == null || terrain.target == null)
        {
            EditorUtility.DisplayDialog(
                "KAVS Location Scout",
                "У World Generator не назначена цель (Target). Сцена не изменена.",
                "OK");
            return;
        }

        if (!EditorUtility.DisplayDialog(
                "Apply menu location",
                $"Применить seed {candidate.seed} и перенести Target на выбранное побережье?\n\n" +
                "Это изменит текущую сцену. Изменения можно отменить через Undo.",
                "Apply",
                "Cancel"))
            return;

        Undo.RecordObject(terrain, "Apply KAVS menu location seed");
        Undo.RecordObject(terrain.target, "Apply KAVS menu location target");

        terrain.seed = candidate.seed;
        terrain.liftTargetAboveGround = false;
        terrain.target.position = candidate.Anchor;
        terrain.target.rotation = Quaternion.Euler(0f, candidate.yaw, 0f);

        ThirdPersonController controller = terrain.target.GetComponentInChildren<ThirdPersonController>();
        if (controller != null && controller.CinemachineCameraTarget != null)
        {
            Undo.RecordObject(controller.CinemachineCameraTarget.transform, "Set KAVS menu preview camera direction");
            controller.CinemachineCameraTarget.transform.rotation =
                Quaternion.Euler(8f, candidate.yaw, 0f);
            EditorUtility.SetDirty(controller.CinemachineCameraTarget.transform);
        }

        terrain.Rebuild();
        EditorUtility.SetDirty(terrain);
        EditorUtility.SetDirty(terrain.target);
        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());

        Debug.Log(
            $"[KAVS Location Scout] Applied seed {candidate.seed}. " +
            $"Target {Format(candidate.Anchor)}, yaw {candidate.yaw:0.0}°. " +
            $"Suggested static camera {Format(candidate.SuggestedCameraPosition)}, " +
            $"look-at {Format(candidate.SuggestedLookAt)}, FOV 56°.");
    }

    private static void CopyCandidate(Candidate candidate)
    {
        string report =
            $"Seed: {candidate.seed}\n" +
            $"Anchor: {Format(candidate.Anchor)}\n" +
            $"Yaw: {candidate.yaw:0.0}\n" +
            $"Camera Position: {Format(candidate.SuggestedCameraPosition)}\n" +
            $"Camera Look At: {Format(candidate.SuggestedLookAt)}\n" +
            "Camera FOV: 56\n" +
            $"Slope: {candidate.slope:0.000}\n" +
            $"Coast Distance: {candidate.coastDistance:0} m\n" +
            $"Ocean Coverage: {candidate.oceanCoverage:P0}\n" +
            $"Score: {candidate.score:0.0}/100";

        EditorGUIUtility.systemCopyBuffer = report;
        Debug.Log("[KAVS Location Scout] Candidate copied to clipboard.\n" + report);
    }

    private static string Format(Vector3 value)
    {
        return $"({value.x:0.0}, {value.y:0.0}, {value.z:0.0})";
    }
}
