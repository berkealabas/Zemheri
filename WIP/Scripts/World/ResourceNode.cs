using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace ForestSurvival
{
    /// <summary>Ağaç, çalı ya da kaya. Toplandıkça tükenir, gün başında yenilenir.</summary>
    public class ResourceNode : NetworkBehaviour
    {
        public static readonly List<ResourceNode> All = new();

        public ResourceType yields = ResourceType.Wood;
        public int maxAmount = 6;
        [Tooltip("Ağaç gibi gürültülü kaynaklar: toplarken ses çıkarır.")]
        public float gatherNoise = 0.3f;
        [SerializeField] GameObject visual;

        public NetworkVariable<int> Remaining = new(0);

        int snapshot;

        public bool IsDepleted => Remaining.Value <= 0;

        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        public override void OnNetworkSpawn()
        {
            if (IsServer) Remaining.Value = maxAmount;
            Remaining.OnValueChanged += OnRemainingChanged;
            OnRemainingChanged(0, Remaining.Value);
        }

        public override void OnNetworkDespawn()
        {
            Remaining.OnValueChanged -= OnRemainingChanged;
        }

        void OnRemainingChanged(int _, int now)
        {
            bool show = now > 0;
            if (visual != null) visual.SetActive(show);
            foreach (var c in GetComponents<Collider>()) c.enabled = show;
        }

        /// <summary>Sunucu: en fazla 'amount' kadar alır, alınan miktarı döner.</summary>
        public int Take(int amount)
        {
            if (!IsServer || IsDepleted) return 0;
            int taken = Mathf.Min(amount, Remaining.Value);
            Remaining.Value -= taken;
            return taken;
        }

        public void TakeSnapshot() => snapshot = Remaining.Value;
        public void RestoreSnapshot() { if (IsServer) Remaining.Value = snapshot; }
        public void Refill() { if (IsServer) Remaining.Value = maxAmount; }
    }
}
