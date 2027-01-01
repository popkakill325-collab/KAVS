using System.Collections;
using System.Collections.Generic;

using UnityEngine;

namespace MicahW.PointGrass {
    using static PointGrassCommon;

    public class PointGrassDisplacementManager : MonoBehaviour {
        public static PointGrassDisplacementManager instance;

        private ComputeBuffer objectsBuffer;
        private List<PointGrassDisplacer> displacers;

        private const int MaxDisplacerCount = 32;
        private readonly ObjectData[] uploadData = new ObjectData[MaxDisplacerCount];
        private int DisplacerCount => displacers != null ? Mathf.Min(displacers.Count, MaxDisplacerCount) : 0;

        public delegate void DisplacementDelegate(PointGrassDisplacementManager manager);
        public static event DisplacementDelegate OnInitialize;

        private void Awake() {
            if (instance != null) { Destroy(this); }
            else {
                instance = this;

                objectsBuffer = new ComputeBuffer(MaxDisplacerCount, ObjectData.stride);
                displacers = new List<PointGrassDisplacer>(MaxDisplacerCount);

                OnInitialize?.Invoke(this);
            }
        }
        private void OnDisable() {
            if (instance == this) {
                instance = null;

                if (objectsBuffer != null)
                {
                    objectsBuffer.Release();
                    objectsBuffer = null;
                }

                if (displacers != null)
                    displacers.Clear();
            }
        }

        private void LateUpdate() { UpdateBuffer(); }

        // Update the compute buffer with the displacers' data
        private void UpdateBuffer()
        {
            if (objectsBuffer == null || displacers == null)
                return;

            int count = DisplacerCount;
            for (int i = 0; i < count; i++)
                uploadData[i] = displacers[i] != null ? displacers[i].GetObjectData() : default;

            if (count > 0)
                objectsBuffer.SetData(uploadData, 0, 0, count);
        }

        // Update functions to add and remove displacers from the internal list.
        // Avoid duplicate registration when a component re-enables during a scene transition.
        public void AddDisplacer(PointGrassDisplacer displacer)
        {
            if (displacer != null && displacers != null && !displacers.Contains(displacer))
                displacers.Add(displacer);
        }

        public void RemoveDisplacer(PointGrassDisplacer displacer)
        {
            if (displacer != null && displacers != null)
                displacers.Remove(displacer);
        }
        
        // Public method to add the displacement buffer to the point grass shader
        public void UpdatePropertyBlock(ref MaterialPropertyBlock block)
        {
            if (objectsBuffer == null)
            {
                block.SetInt(ID_ObjCount, 0);
                return;
            }

            block.SetBuffer(ID_ObjBuff, objectsBuffer);
            block.SetInt(ID_ObjCount, DisplacerCount);
        }
    }
}