using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace ForestSurvival
{
    /// <summary>
    /// Yaprakların altına gizlenmiş ayı kapanı. Üstüne basan oyuncuyu yakalar, can yavaşça gider
    /// ve oyuncu bağırır (canavarları çeker). Arkadaşlar E'ye basılı tutarak açar: iki kişiyle hızlı.
    /// Kapan yakından görünür; eğilip yavaş yürüyen daha uzaktan fark eder.
    /// </summary>
    public class BearTrap : NetworkBehaviour
    {
        public static readonly List<BearTrap> All = new();

        public float triggerRadius = 0.6f;
        public float snapDamage = 15f;
        public float seenStanding = 2.2f;
        public float seenCrouching = 5f;

        [Tooltip("Açık çeneler (kurulu kapan)")] public GameObject openVisual;
        [Tooltip("Kapanmış çeneler")] public GameObject closedVisual;

        public NetworkVariable<bool> Armed = new(true);

        Renderer[] openRenderers;
        bool shown = true;

        public override void OnNetworkSpawn()
        {
            All.Add(this);
            Armed.OnValueChanged += (_, __) => RefreshVisual();
            if (openVisual != null) openRenderers = openVisual.GetComponentsInChildren<Renderer>(true);
            RefreshVisual();
        }

        public override void OnNetworkDespawn() => All.Remove(this);

        void RefreshVisual()
        {
            if (openVisual != null) openVisual.SetActive(Armed.Value);
            if (closedVisual != null) closedVisual.SetActive(!Armed.Value);
        }

        void Update()
        {
            if (IsServer && Armed.Value) CheckStep();
            UpdateVisibility();
        }

        void CheckStep()
        {
            foreach (var p in PlayerStats.All)
            {
                if (p == null || !p.IsAlive || p.Hold.Value != Restraint.None) continue;
                var d = p.transform.position - transform.position;
                if (Mathf.Abs(d.y) > 1.3f) continue;
                d.y = 0f;
                if (d.magnitude > triggerRadius) continue;
                Snap(p);
                return;
            }
        }

        void Snap(PlayerStats p)
        {
            Armed.Value = false;
            p.ServerTrap(this);
            p.Damage(snapDamage);
            NoiseEvents.Emit(transform.position, 45f, p);
            SnapRpc(p.OwnerClientId);
        }

        [Rpc(SendTo.Everyone)]
        void SnapRpc(ulong victim)
        {
            GameAudio.Play("snap", transform.position, 1f, 0.05f);
            GameAudio.Play("scream", transform.position + Vector3.up, 0.9f, 0.1f);
            FxManager.Emit(FxManager.Burst.Leaves, transform.position + Vector3.up * 0.2f, 16);
            var nm = NetworkManager;
            if (nm != null && nm.LocalClientId == victim)
                nm.LocalClient?.PlayerObject?.GetComponent<PlayerController>()?.AddShake(0.6f);
        }

        /// <summary>İstemci: kapanın çeneleri ancak yakından (eğilince daha uzaktan) görünür.</summary>
        void UpdateVisibility()
        {
            if (openRenderers == null || !Armed.Value) return;
            bool show = false;
            var nm = NetworkManager;
            var me = nm != null ? nm.LocalClient?.PlayerObject : null;
            if (me != null)
            {
                var ctrl = me.GetComponent<PlayerController>();
                float range = ctrl != null && ctrl.IsCrouching ? seenCrouching : seenStanding;
                show = (me.transform.position - transform.position).sqrMagnitude < range * range;
            }
            else show = true; // sunucu tek başına/editör
            if (show == shown) return;
            shown = show;
            foreach (var r in openRenderers) if (r != null) r.enabled = show;
        }
    }
}
