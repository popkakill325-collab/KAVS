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
    /// Temporary compile-time compatibility type referenced by the unchanged Audio/Water consumers.
    /// This is not a character implementation and must not be attached to a GameObject.
    /// A KCC adapter must not treat this as its movement base: current audio/water consumers
    /// still require Unity CharacterController semantics and need a separate decoupling change.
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
