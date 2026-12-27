using System;
using UnityEngine;

namespace StarterAssets
{
    /// <summary>
    /// Optional movement-state contract used by water-aware character integrations.
    /// The provider reports physical state; it does not move an object.
    /// </summary>
    public interface ICharacterWaterMovement
    {
        bool IsSwimming { get; }
        Vector3 WaterVelocity { get; }
        Vector3 GetMovementAcceleration(
            Vector3 playerVelocity, float bodyMassKg, float gravityMagnitude, float deltaTime);
    }

    /// <summary>
    /// Abstract compatibility surface required by the existing audio and water modules.
    /// It contains no input, locomotion, camera or physics implementation.
    /// A future KCC-backed character may derive from it and publish the required state/events.
    /// </summary>
    public abstract class FirstPersonController : MonoBehaviour
    {
        public event Action JumpStarted;
        public event Action Landed;

        public abstract bool IsSprinting { get; }
        public abstract bool IsSwimming { get; }
        public abstract bool CanPlayFootsteps { get; }
        public abstract bool HasGroundContact { get; }
        public abstract LayerMask GroundLayers { get; }

        protected void RaiseJumpStarted() => JumpStarted?.Invoke();
        protected void RaiseLanded() => Landed?.Invoke();
    }
}
