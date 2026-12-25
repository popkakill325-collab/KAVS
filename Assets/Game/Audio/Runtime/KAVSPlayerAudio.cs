using KAVS.Water;
using KAVS.World;
using StarterAssets;
using UnityEngine;

namespace KAVS.Audio
{
    /// <summary>
    /// Player-local sound playback. Dry footsteps sample the dominant runtime Terrain alphamap layer;
    /// water footsteps and splashes are driven by KAVSWaterInteractor.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CharacterController), typeof(AudioSource))]
    [DefaultExecutionOrder(200)]
    public sealed class KAVSPlayerAudio : MonoBehaviour
    {
        const string LibraryResourceName = "KAVSAudioLibrary";
        const float WalkStepDistance = 1.02f;
        const float RunStepDistance = 1.40f;
        const float TeleportDistance = 8f;

        // Ground history: 5 surfaces x 4 actions; water history occupies the final 5 slots.
        readonly int[] lastClipIndices = new int[25];

        [SerializeField] KAVSAudioLibrary library;
        [SerializeField, Range(0f, 1f)] float walkVolume = 0.32f;
        [SerializeField, Range(0f, 1f)] float runVolume = 0.35f;
        [SerializeField, Range(0f, 1f)] float jumpVolume = 0.30f;
        [SerializeField, Range(0f, 1f)] float landingVolume = 0.40f;
        [SerializeField, Range(0f, 1f)] float waterStepVolume = 0.32f;
        [SerializeField, Range(0f, 1f)] float waterSmallSplashVolume = 0.36f;
        [SerializeField, Range(0f, 1f)] float waterBigSplashVolume = 0.52f;

        AudioSource audioSource;
        CharacterController characterController;
        FirstPersonController movementController;
        KAVSWaterInteractor waterInteractor;

        Vector3 lastPosition;
        float distanceSinceStep;
        bool hasLastPosition;

        public static void Ensure(GameObject target)
        {
            if (target != null && target.GetComponent<KAVSPlayerAudio>() == null)
                target.AddComponent<KAVSPlayerAudio>();
        }

        void Awake()
        {
            characterController = GetComponent<CharacterController>();
            movementController = GetComponent<FirstPersonController>();
            waterInteractor = GetComponent<KAVSWaterInteractor>();

            audioSource = GetComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.loop = false;
            audioSource.spatialBlend = 0f;
            audioSource.dopplerLevel = 0f;
            audioSource.volume = 1f;

            for (int i = 0; i < lastClipIndices.Length; i++)
                lastClipIndices[i] = -1;

            LoadLibrary();
            lastPosition = transform.position;
            hasLastPosition = true;
        }

        void OnEnable()
        {
            if (movementController == null)
                movementController = GetComponent<FirstPersonController>();

            if (movementController != null)
            {
                movementController.JumpStarted -= OnJumpStarted;
                movementController.Landed -= OnLanded;
                movementController.JumpStarted += OnJumpStarted;
                movementController.Landed += OnLanded;
            }

            hasLastPosition = false;
            distanceSinceStep = 0f;
        }

        void OnDisable()
        {
            if (movementController == null)
                return;

            movementController.JumpStarted -= OnJumpStarted;
            movementController.Landed -= OnLanded;
        }

        void LateUpdate()
        {
            Vector3 position = transform.position;
            if (!hasLastPosition)
            {
                lastPosition = position;
                hasLastPosition = true;
                return;
            }

            Vector3 delta = position - lastPosition;
            lastPosition = position;

            if (waterInteractor == null)
                waterInteractor = GetComponent<KAVSWaterInteractor>();

            if (waterInteractor != null && waterInteractor.IsInWater)
            {
                distanceSinceStep = 0f;
                return;
            }

            if (movementController == null || !movementController.Grounded ||
                characterController == null || !characterController.enabled ||
                !characterController.isGrounded)
            {
                distanceSinceStep = 0f;
                return;
            }

            Vector3 horizontalDelta = new Vector3(delta.x, 0f, delta.z);
            float travelled = horizontalDelta.magnitude;
            if (travelled <= 0.0001f || travelled > TeleportDistance)
            {
                if (travelled > TeleportDistance)
                    distanceSinceStep = 0f;
                return;
            }

            distanceSinceStep += travelled;
            bool running = movementController.IsSprinting;
            float stepDistance = running ? RunStepDistance : WalkStepDistance;
            int stepsPlayed = 0;

            while (distanceSinceStep >= stepDistance && stepsPlayed < 2)
            {
                distanceSinceStep -= stepDistance;
                PlayGroundFootstep(running);
                stepsPlayed++;
            }
        }

        void LoadLibrary()
        {
            if (library == null)
                library = Resources.Load<KAVSAudioLibrary>(LibraryResourceName);

            if (library == null)
            {
                Debug.LogWarning(
                    "[KAVS Audio] Runtime library is missing. Run KAVS/Audio/Rebuild Runtime Audio in the Unity Editor.",
                    this);
                return;
            }

            audioSource.outputAudioMixerGroup = library.sfxGroup;
        }

        void OnJumpStarted()
        {
            if (IsInWater || library == null)
                return;

            PlayGroundAction(KAVSAudioAction.Jump, jumpVolume);
        }

        void OnLanded()
        {
            if (IsInWater || library == null)
                return;

            PlayGroundAction(KAVSAudioAction.Landing, landingVolume);
        }

        bool IsInWater
        {
            get
            {
                if (waterInteractor == null)
                    waterInteractor = GetComponent<KAVSWaterInteractor>();
                return waterInteractor != null && waterInteractor.IsInWater;
            }
        }

        void PlayGroundFootstep(bool running)
        {
            PlayGroundAction(
                running ? KAVSAudioAction.Run : KAVSAudioAction.Walk,
                running ? runVolume : walkVolume);
        }

        void PlayGroundAction(KAVSAudioAction action, float volume)
        {
            if (library == null)
                return;

            KAVSAudioSurface surface = SampleTerrainSurface();
            AudioClip[] clips = library.GetGroundClips(surface, action);
            int historyIndex = (int)surface * 4 + (int)action;
            PlayRandom(clips, volume, historyIndex);
        }

        KAVSAudioSurface SampleTerrainSurface()
        {
            if (characterController == null)
                return KAVSAudioSurface.Grass;

            Bounds bounds = characterController.bounds;
            Vector3 origin = new Vector3(bounds.center.x, bounds.min.y + 0.45f, bounds.center.z);
            int layerMask = movementController != null && movementController.GroundLayers.value != 0
                ? movementController.GroundLayers.value
                : Physics.DefaultRaycastLayers;

            if (!Physics.Raycast(origin, Vector3.down, out RaycastHit hit, 1.25f,
                    layerMask, QueryTriggerInteraction.Ignore))
                return KAVSAudioSurface.Grass;

            Terrain terrain = hit.collider.GetComponent<Terrain>();
            if (terrain == null)
                terrain = hit.collider.GetComponentInParent<Terrain>();

            TerrainData data = terrain != null ? terrain.terrainData : null;
            if (data == null || data.alphamapWidth <= 0 || data.alphamapHeight <= 0)
                return KAVSAudioSurface.Grass;

            Vector3 local = terrain.transform.InverseTransformPoint(hit.point);
            float u = Mathf.Clamp01(local.x / Mathf.Max(0.001f, data.size.x));
            float v = Mathf.Clamp01(local.z / Mathf.Max(0.001f, data.size.z));
            int x = Mathf.Clamp(Mathf.FloorToInt(u * data.alphamapWidth), 0, data.alphamapWidth - 1);
            int y = Mathf.Clamp(Mathf.FloorToInt(v * data.alphamapHeight), 0, data.alphamapHeight - 1);

            // Match footstep distribution to the visible Terrain blend instead of switching
            // only when a secondary layer becomes the single dominant one.
            float[,,] weights = data.GetAlphamaps(x, y, 1, 1);
            int layerCount = Mathf.Min(weights.GetLength(2), TerrainColor.LayerCount);
            if (layerCount <= 0)
                return KAVSAudioSurface.Grass;

            float totalWeight = 0f;
            for (int i = 0; i < layerCount; i++)
                totalWeight += Mathf.Max(0f, weights[0, 0, i]);

            if (totalWeight <= 0.0001f)
                return KAVSAudioSurface.Grass;

            float selection = Random.value * totalWeight;
            int selectedLayer = layerCount - 1;
            for (int i = 0; i < layerCount; i++)
            {
                selection -= Mathf.Max(0f, weights[0, 0, i]);
                if (selection <= 0f)
                {
                    selectedLayer = i;
                    break;
                }
            }

            // KAVS Terrain uses the fixed TerrainColor order: Grass, Soil, Limestone, Sand, Snow.
            // SOIL is intentionally mapped to the existing Mud recording set.
            switch (selectedLayer)
            {
                case TerrainColor.LayerGrass: return KAVSAudioSurface.Grass;
                case TerrainColor.LayerSoil: return KAVSAudioSurface.Mud;
                case TerrainColor.LayerLimestone: return KAVSAudioSurface.Rock;
                case TerrainColor.LayerSand: return KAVSAudioSurface.Sand;
                case TerrainColor.LayerSnow: return KAVSAudioSurface.Snow;
                default: return KAVSAudioSurface.Grass;
            }
        }

        public void PlayWaterFootstep(bool wading)
        {
            if (library == null)
                return;

            if (wading)
            {
                PlayRandom(library.waterWading, waterStepVolume, 22);
                return;
            }

            bool running = movementController != null && movementController.IsSprinting;
            PlayRandom(running ? library.waterRun : library.waterWalk,
                waterStepVolume, running ? 21 : 20);
        }

        public void PlayWaterSplash(bool big)
        {
            if (library == null)
                return;

            PlayRandom(big ? library.waterSplashBig : library.waterSplashSmall,
                big ? waterBigSplashVolume : waterSmallSplashVolume, big ? 24 : 23);
        }

        void PlayRandom(AudioClip[] clips, float volume, int historyIndex)
        {
            if (audioSource == null || clips == null || clips.Length == 0)
                return;

            int index = Random.Range(0, clips.Length);
            int previous = lastClipIndices[historyIndex];
            if (clips.Length > 1 && index == previous)
                index = (index + Random.Range(1, clips.Length)) % clips.Length;

            lastClipIndices[historyIndex] = index;
            AudioClip clip = clips[index];
            if (clip != null)
                audioSource.PlayOneShot(clip, Mathf.Clamp01(volume));
        }
    }
}
