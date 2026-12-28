using System;
using UnityEngine;

namespace KAVS.World.Trees.Chopping
{
    /// <summary>Scales an object to nothing around a point, then calls back and destroys it.</summary>
    public sealed class ShrinkAway : MonoBehaviour
    {
        private Vector3 _pivot, _offset, _scale;
        private float _duration, _time;
        private Action _done;
        private bool _destroyGameObject = true;

        public static void Begin(GameObject go, float duration, Vector3 pivot, Action done = null, bool destroyGameObject = true)
        {
            if (go.GetComponent<ShrinkAway>() != null) return;
            foreach (var c in go.GetComponentsInChildren<Collider>()) c.enabled = false;
            var body = go.GetComponent<Rigidbody>();
            if (body != null)
            {
                body.interpolation = RigidbodyInterpolation.None;
                body.isKinematic = true;
            }
            var s = go.AddComponent<ShrinkAway>();
            s._pivot = pivot;
            s._offset = go.transform.position - pivot;
            s._scale = go.transform.localScale;
            s._duration = Mathf.Max(0.05f, duration);
            s._done = done;
            s._destroyGameObject = destroyGameObject;
        }

        private void Update()
        {
            _time += Time.deltaTime;
            float u = Mathf.Clamp01(_time / _duration);
            // a tiny swell first, then in
            float k = (1f - u * u) * (1f + 0.12f * Mathf.Sin(Mathf.Clamp01(u * 3f) * Mathf.PI));
            transform.position = _pivot + _offset * k;
            transform.localScale = _scale * k;
            if (u < 1f) return;
            _done?.Invoke();
            if (_destroyGameObject) Destroy(gameObject);
            else Destroy(this);
        }
    }
}
