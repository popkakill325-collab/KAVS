using System;
using System.Collections.Generic;
using UnityEngine;

namespace KAVS.World.Trees.Chopping
{
    /// <summary>Receives picked up wood. Put it on the player or the camera.</summary>
    public sealed class WoodInventory : MonoBehaviour
    {
        public static WoodInventory Active { get; private set; }

        [Tooltip("Horizontal distance at which wood flies here. About 3 for a character, large for a free camera.")]
        public float magnetRadius = 40f;

        public event Action<TreeProfile, int> Changed;

        private readonly Dictionary<string, int> _wood = new Dictionary<string, int>();

        public int Total { get; private set; }

        public int Count(string type) => _wood.TryGetValue(type, out int n) ? n : 0;

        public void Add(TreeProfile type, int amount)
        {
            _wood[type.matchName] = Count(type.matchName) + amount;
            Total += amount;
            Changed?.Invoke(type, amount);
        }

        private void OnEnable() => Active = this;

        private void OnDisable()
        {
            if (Active == this) Active = null;
        }
    }
}
