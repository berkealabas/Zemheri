using System.Collections;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace ForestSurvival
{
    /// <summary>
    /// Oyuncuların inşa ettiği yapı: çatı, meşale, su arıtıcı.
    /// Önce yarı saydam taslak olarak konur; oyuncular çekiçle vurdukça parçalar alttan üste belirir.
    /// Yapı ancak tamamlanınca işe yarar.
    /// </summary>
    public class Structure : NetworkBehaviour
    {
        public static readonly List<Structure> All = new();

        public StructureType type;
        [Tooltip("Tamamlanmak için gereken çekiç vuruşu.")]
        public int workRequired = 6;

        public NetworkVariable<int> Work = new(0);

        public bool IsComplete => Work.Value >= workRequired;
        public float Progress => workRequired <= 0 ? 1f : Mathf.Clamp01(Work.Value / (float)workRequired);

        readonly List<Renderer> parts = new();
        readonly List<Material[]> realMats = new();
        readonly List<Vector3> realScales = new();
        int shownParts = -1;
        static Material ghostMat;

        public static int Count(StructureType t)
        {
            int n = 0;
            foreach (var s in All) if (s.type == t && s.IsSpawned && s.IsComplete) n++;
            return n;
        }

        public override void OnNetworkSpawn()
        {
            All.Add(this);
            CollectParts();
            Work.OnValueChanged += OnWorkChanged;
            ApplyVisual(false);
        }

        public override void OnNetworkDespawn()
        {
            All.Remove(this);
            Work.OnValueChanged -= OnWorkChanged;
        }

        void CollectParts()
        {
            parts.Clear(); realMats.Clear(); realScales.Clear();
            foreach (var r in GetComponentsInChildren<Renderer>(true)) parts.Add(r);
            // Alttan üste, sonra soldan sağa
            parts.Sort((a, b) =>
            {
                int c = a.bounds.min.y.CompareTo(b.bounds.min.y);
                return c != 0 ? c : a.bounds.center.x.CompareTo(b.bounds.center.x);
            });
            foreach (var r in parts)
            {
                realMats.Add(r.sharedMaterials);
                realScales.Add(r.transform.localScale);
            }
        }

        static Material Ghost()
        {
            if (ghostMat != null) return ghostMat;
            ghostMat = FxManager.FromTemplate("SpritesDefault", "Sprites/Default");
            ghostMat.color = new Color(0.55f, 0.85f, 1f, 0.32f);
            return ghostMat;
        }

        void OnWorkChanged(int _, int __) => ApplyVisual(true);

        void ApplyVisual(bool animate)
        {
            int built = IsComplete ? parts.Count : Mathf.FloorToInt(Progress * parts.Count);
            for (int i = 0; i < parts.Count; i++)
            {
                var r = parts[i];
                if (r == null) continue;
                bool isBuilt = i < built;
                if (isBuilt)
                {
                    r.sharedMaterials = realMats[i];
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                    if (animate && i >= shownParts && shownParts >= 0) StartCoroutine(PopIn(r.transform, realScales[i]));
                }
                else
                {
                    var ghosts = new Material[r.sharedMaterials.Length];
                    for (int k = 0; k < ghosts.Length; k++) ghosts[k] = Ghost();
                    r.sharedMaterials = ghosts;
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
            }
            shownParts = built;

            bool complete = IsComplete;
            foreach (var l in GetComponentsInChildren<Light>(true)) l.enabled = complete;
            var ls = GetComponent<LightSource>();
            if (ls != null) ls.enabled = complete;
            foreach (var c in GetComponentsInChildren<Collider>(true)) c.isTrigger = !complete && type != StructureType.WaterPurifier;
        }

        IEnumerator PopIn(Transform t, Vector3 target)
        {
            FxManager.Emit(FxManager.Burst.Dust, t.position, 4);
            yield return Ease.Tween(0.25f, k => { if (t != null) t.localScale = target * Mathf.LerpUnclamped(0.2f, 1f, k); }, Ease.OutBack);
        }

        /// <summary>Sunucu: inşaya katkı ekler.</summary>
        public void ServerAddWork(int amount, ulong builderId, Vector3 builderPos)
        {
            if (!IsServer || IsComplete) return;
            Work.Value = Mathf.Min(workRequired, Work.Value + amount);
            BuildHitFxRpc(builderId, builderPos, IsComplete);
        }

        /// <summary>Sunucu: asit yağmuru gibi hasarlar yapıyı geri taslağa döndürür.</summary>
        public void ServerDamage(int amount)
        {
            if (!IsServer || Work.Value <= 0) return;
            Work.Value = Mathf.Max(0, Work.Value - amount);
            DamageFxRpc();
        }

        [Rpc(SendTo.Everyone)]
        void DamageFxRpc()
        {
            var pos = transform.position + Vector3.up * 2.6f;
            FxManager.Emit(FxManager.Burst.Leaves, pos, 10);
            FxManager.Shake(transform, 2.5f, 0.3f);
            GameAudio.Play("stone", pos, 0.6f, 0.2f);
            FxManager.Float(pos + Vector3.up * 0.3f, "Asit çatıyı eritiyor! Onar!", new Color(0.7f, 1f, 0.3f));
        }

        [Rpc(SendTo.Everyone)]
        void BuildHitFxRpc(ulong builderId, Vector3 builderPos, bool completed)
        {
            var dir = builderPos - transform.position; dir.y = 0f;
            var pos = transform.position + Vector3.up * 1.2f + (dir.sqrMagnitude > 0.01f ? dir.normalized * 0.8f : Vector3.zero);
            GameAudio.Play("build", pos);
            FxManager.Emit(FxManager.Burst.WoodChips, pos, 5);
            FxManager.Shake(transform, 1.5f, 0.2f);

            var nm = NetworkManager;
            bool mine = nm != null && nm.LocalClientId == builderId;
            if (mine) nm.LocalClient?.PlayerObject?.GetComponent<PlayerController>()?.AddShake(0.06f);

            if (completed)
            {
                GameAudio.Play("sting", pos, 0.7f, 0f);
                FxManager.Emit(FxManager.Burst.Dust, transform.position + Vector3.up * 0.3f, 18);
                FxManager.Float(transform.position + Vector3.up * 2.6f, $"{Names.Of(type)} tamamlandı!", new Color(0.6f, 1f, 0.5f));
            }
        }
    }
}
