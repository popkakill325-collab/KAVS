using System;

namespace Unity.Burst
{
    public enum FloatPrecision { Standard, High, Medium, Low }
    public enum FloatMode { Default, Strict, Deterministic, Fast }
    [AttributeUsage(AttributeTargets.All)]
    public class BurstCompileAttribute : Attribute
    {
        public bool CompileSynchronously;
        public BurstCompileAttribute() { }
        public BurstCompileAttribute(FloatPrecision p, FloatMode m) { }
    }
}

namespace Unity.Collections
{
    public enum Allocator { Invalid, None, Temp, TempJob, Persistent }
    public enum NativeArrayOptions { UninitializedMemory, ClearMemory }

    [AttributeUsage(AttributeTargets.Field)] public class ReadOnlyAttribute : Attribute { }
    [AttributeUsage(AttributeTargets.Field)] public class WriteOnlyAttribute : Attribute { }
    [AttributeUsage(AttributeTargets.Field)] public class DeallocateOnJobCompletionAttribute : Attribute { }

    public struct NativeArray<T> : IDisposable where T : struct
    {
        T[] data;
        public static int TotalAllocations { get; private set; }

        public NativeArray(int length, Allocator a, NativeArrayOptions o = NativeArrayOptions.ClearMemory)
        {
            data = new T[length];
            TotalAllocations++;
        }

        public int Length => data.Length;
        public bool IsCreated => data != null;
        public T this[int i] { get => data[i]; set => data[i] = value; }
        public void Dispose() { data = null; }
        public void CopyFrom(T[] src) { Array.Copy(src, data, src.Length); }
        public T[] ToArray() { return (T[])data.Clone(); }
    }
}

namespace Unity.Collections.LowLevel.Unsafe
{
    [AttributeUsage(AttributeTargets.Field)] public class NativeDisableParallelForRestrictionAttribute : Attribute { }
}

namespace Unity.Jobs
{
    public interface IJob { void Execute(); }
    public interface IJobParallelFor { void Execute(int index); }

    public struct JobHandle
    {
        public static int CompleteFailuresRemaining { get; set; }
        public bool IsCompleted => true;

        public void Complete()
        {
            if (CompleteFailuresRemaining > 0)
            {
                CompleteFailuresRemaining--;
                throw new InvalidOperationException("Injected JobHandle.Complete failure for Terrain lifecycle tests.");
            }
        }

        public static void ScheduleBatchedJobs() { }
        public static JobHandle CombineDependencies(JobHandle a, JobHandle b) => default;
    }

    public static class IJobExtensions
    {
        public static JobHandle Schedule<T>(this T job, JobHandle dependency = default) where T : struct, IJob { job.Execute(); return default; }
        public static void Run<T>(this T job) where T : struct, IJob { job.Execute(); }
    }

    public static class IJobParallelForExtensions
    {
        public static int ScheduleCallCount { get; set; }
        public static int FailAtScheduleCall { get; set; }

        public static JobHandle Schedule<T>(this T job, int n, int batch, JobHandle dependency = default) where T : struct, IJobParallelFor
        {
            ScheduleCallCount++;
            if (FailAtScheduleCall > 0 && ScheduleCallCount == FailAtScheduleCall)
            {
                FailAtScheduleCall = 0;
                throw new InvalidOperationException("Injected IJobParallelFor.Schedule failure for Terrain lifecycle tests.");
            }

            for (int i = 0; i < n; i++) job.Execute(i);
            return default;
        }
    }
}


namespace Unity.Profiling
{
    public readonly struct ProfilerMarker
    {
        public ProfilerMarker(string name) { }
        public AutoScope Auto() => default;

        public readonly struct AutoScope : IDisposable
        {
            public void Dispose() { }
        }
    }
}
