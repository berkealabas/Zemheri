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

        /// <summary>Sunucu çağırır: herkesin ekranında vuruş efekti, son vuruşta ağaç devrilir.</summary>
        public void ServerPlayHit(ulong gathererId, int amount, Vector3 gathererPos)
        {
            if (IsServer) HitFxRpc(gathererId, amount, gathererPos, IsDepleted);
        }

        [Rpc(SendTo.Everyone)]
        void HitFxRpc(ulong gathererId, int amount, Vector3 gathererPos, bool depleted)
        {
            var toGatherer = gathererPos - transform.position; toGatherer.y = 0f;
            toGatherer = toGatherer.sqrMagnitude > 0.01f ? toGatherer.normalized : Vector3.forward;
            bool tree = yields == ResourceType.Wood;
            var hitPos = transform.position + toGatherer * (tree ? 0.45f : 0.7f) + Vector3.up * (tree ? 1.2f : 0.6f);

            switch (yields)
            {
                case ResourceType.Wood:
                    FxManager.Emit(FxManager.Burst.WoodChips, hitPos, 6, toGatherer * 0.6f);
                    FxManager.Emit(FxManager.Burst.Bark, hitPos, 5, toGatherer * 0.8f);
                    FxManager.Emit(FxManager.Burst.Sawdust, hitPos, 14, toGatherer * 0.5f);
                    FxManager.Emit(FxManager.Burst.Leaves, transform.position + Vector3.up * 4.5f, 4);
                    GameAudio.Play("chop", hitPos);
                    break;
                case ResourceType.Stone:
                    FxManager.Emit(FxManager.Burst.StoneSparks, hitPos, 6, toGatherer * 0.6f);
                    FxManager.Emit(FxManager.Burst.Sparks, hitPos, 12, toGatherer * 0.8f);
                    GameAudio.Play("stone", hitPos);
                    break;
                default:
                    FxManager.Emit(FxManager.Burst.Leaves, hitPos, 8);
                    GameAudio.Play("rustle", hitPos);
                    break;
            }

            if (visual != null && !depleted) FxManager.Shake(visual.transform, tree ? 3.5f : 6f, tree ? 0.35f : 0.25f);

            var nm = NetworkManager;
            if (tree && nm != null && nm.LocalClientId == gathererId)
                nm.LocalClient?.PlayerObject?.GetComponent<PlayerController>()?.AddShake(0.1f);
            if (nm != null && nm.LocalClientId == gathererId && amount > 0)
            {
                FxManager.Float(hitPos + Vector3.up * 0.4f, $"+{amount} {Names.Of(yields)}", new Color(1f, 0.92f, 0.6f));
                GameAudio.Play("pickup", null, 0.6f);
                nm.LocalClient?.PlayerObject?.GetComponent<PlayerController>()?.AddShake(tree ? 0.12f : 0.08f);
            }

            if (depleted && tree && visual != null) FxManager.FellTree(visual.transform, gathererPos);
            else if (depleted) FxManager.Emit(FxManager.Burst.Dust, transform.position + Vector3.up * 0.4f, 10);
        }

        public void TakeSnapshot() => snapshot = Remaining.Value;
        public void RestoreSnapshot() { if (IsServer) Remaining.Value = snapshot; }
        public void Refill() { if (IsServer) Remaining.Value = maxAmount; }
    }
}
