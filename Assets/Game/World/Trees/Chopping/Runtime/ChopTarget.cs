using UnityEngine;

namespace KAVS.World.Trees.Chopping
{
    public struct HitInfo
    {
        public Vector3 point;
        /// <summary>Horizontal, from the chopper toward the target. The tree falls this way.</summary>
        public Vector3 direction;
        public int damage;

        public HitInfo(Vector3 point, Vector3 direction, int damage = 1)
        {
            direction.y = 0f;
            this.point = point;
            this.direction = direction.sqrMagnitude > 1e-6f ? direction.normalized : Vector3.forward;
            this.damage = damage;
        }
    }

    public interface IChoppable
    {
        bool Chop(HitInfo hit);
    }

    /// <summary>The one cycle shared by trees, logs and stumps: hit, shake, particles, give way.</summary>
    public abstract class ChopTarget : MonoBehaviour, IChoppable
    {
        public TreeProfile profile;
        private int _health;
        private bool _ready, _dead;

        // shake state
        private Transform _shaken;
        private Quaternion _rest;
        private Vector3 _axis;
        private float _shakeTime = -1f, _shakeAngle;

        public bool IsAlive => !_dead;
        protected abstract int MaxHealth { get; }
        /// <summary>Transform that wobbles on a hit.</summary>
        protected abstract Transform ShakeRoot { get; }
        protected virtual float ShakeAngle => 2.4f;

        protected void ResetTargetState()
        {
            StopShake();
            _health = 0;
            _ready = false;
            _dead = false;
        }

        protected void ResetHealth()
        {
            _health = Mathf.Max(1, MaxHealth);
            _ready = true;
            _dead = false;
        }

        public bool Chop(HitInfo hit)
        {
            if (_dead || profile == null || !isActiveAndEnabled) return false;
            if (!_ready) ResetHealth();
            _health -= Mathf.Max(1, hit.damage);
            OnHit(hit);
            if (_health > 0)
            {
                StartShake(hit.direction);
                return true;
            }
            _dead = true;
            StopShake();
            OnDepleted(hit);
            return true;
        }

        protected abstract void OnHit(HitInfo hit);
        protected abstract void OnDepleted(HitInfo hit);

        private void StartShake(Vector3 direction)
        {
            if (_shakeTime < 0f)
            {
                _shaken = ShakeRoot;
                _rest = _shaken.localRotation;   // local: a log may be rolling under its visual
            }
            _axis = Vector3.Cross(Vector3.up, direction).normalized;
            _shakeAngle = ShakeAngle;
            _shakeTime = 0f;
        }

        protected void StopShake()
        {
            if (_shakeTime >= 0f && _shaken != null) _shaken.localRotation = _rest;
            _shakeTime = -1f;
        }

        protected virtual void LateUpdate()
        {
            if (_shakeTime < 0f) return;
            _shakeTime += Time.deltaTime;
            if (_shakeTime > 0.4f) { StopShake(); return; }
            float angle = _shakeAngle * Mathf.Exp(-_shakeTime * 9f) * Mathf.Sin(_shakeTime * 40f);
            Quaternion still = _shaken.parent != null ? _shaken.parent.rotation * _rest : _rest;
            _shaken.rotation = Quaternion.AngleAxis(angle, _axis) * still;
        }
    }
}
