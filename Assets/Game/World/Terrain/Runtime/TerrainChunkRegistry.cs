using System;
using System.Collections.Generic;
using Unity.Mathematics;

namespace KAVS.World
{
    /// <summary>
    /// Owns the resident Terrain chunk index and reusable chunk pool.
    /// Multi-frame scans pin the dictionary against structural changes until the scan completes.
    /// </summary>
    internal sealed class TerrainChunkRegistry
    {
        readonly Dictionary<int2, InfiniteTerrain.Chunk> active =
            new Dictionary<int2, InfiniteTerrain.Chunk>();
        readonly Stack<InfiniteTerrain.Chunk> pool =
            new Stack<InfiniteTerrain.Chunk>();

        Dictionary<int2, InfiniteTerrain.Chunk>.Enumerator activeScan;
        bool activeScanInProgress;

        public int Count => active.Count;
        public int PoolCount => pool.Count;
        public bool IsActiveScanInProgress => activeScanInProgress;

        // A value-only collection is safe for observation; all structural writes stay behind this API.
        public Dictionary<int2, InfiniteTerrain.Chunk>.ValueCollection Values => active.Values;

        public bool TryGetValue(int2 coord, out InfiniteTerrain.Chunk chunk) =>
            active.TryGetValue(coord, out chunk);

        public bool ContainsKey(int2 coord) => active.ContainsKey(coord);

        public void Publish(InfiniteTerrain.Chunk chunk)
        {
            if (chunk == null)
                throw new ArgumentNullException(nameof(chunk));
            EnsureNoActiveScan("publish a chunk");
            if (active.ContainsKey(chunk.coord))
                throw new InvalidOperationException(
                    $"Terrain chunk {chunk.coord.x},{chunk.coord.y} is already resident.");

            active.Add(chunk.coord, chunk);
        }

        public bool Remove(int2 coord)
        {
            EnsureNoActiveScan("remove a chunk");
            return active.Remove(coord);
        }

        public bool TryTakePooled(out InfiniteTerrain.Chunk chunk)
        {
            if (pool.Count == 0)
            {
                chunk = null;
                return false;
            }

            chunk = pool.Pop();
            return true;
        }

        public void ReturnPooled(InfiniteTerrain.Chunk chunk)
        {
            if (chunk != null)
                pool.Push(chunk);
        }

        public void BeginActiveScan()
        {
            CancelActiveScan();
            if (active.Count == 0)
                return;

            activeScan = active.GetEnumerator();
            activeScanInProgress = true;
        }

        public bool TryMoveNextActive(out KeyValuePair<int2, InfiniteTerrain.Chunk> entry)
        {
            entry = default;
            if (!activeScanInProgress)
                return false;

            if (activeScan.MoveNext())
            {
                entry = activeScan.Current;
                return true;
            }

            CancelActiveScan();
            return false;
        }

        public void CancelActiveScan()
        {
            activeScan.Dispose();
            activeScan = default;
            activeScanInProgress = false;
        }

        public bool TryTakeAnyActive(out InfiniteTerrain.Chunk chunk)
        {
            EnsureNoActiveScan("clear resident chunks");

            KeyValuePair<int2, InfiniteTerrain.Chunk> entry;
            using (var iterator = active.GetEnumerator())
            {
                if (!iterator.MoveNext())
                {
                    chunk = null;
                    return false;
                }

                entry = iterator.Current;
            }

            // Dispose the short-lived enumerator before changing the dictionary version.
            active.Remove(entry.Key);
            chunk = entry.Value;
            return true;
        }

        void EnsureNoActiveScan(string operation)
        {
            if (activeScanInProgress)
                throw new InvalidOperationException(
                    $"Cannot {operation} while the resident chunk dictionary is being scanned.");
        }
    }
}