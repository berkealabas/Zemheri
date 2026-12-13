using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace ForestSurvival
{
    /// <summary>
    /// Yaprakların altına gizlenmiş tuzak. Üç türü var:
    ///  - Ayı kapanı: ayağı yakalar, can akar, bağırırsın. Arkadaşlar açar ya da mini oyunla kendin zorlarsın.
    ///  - İp tuzağı: seni ağaca baş aşağı asar. Arkadaşın ipi keser; yoksa bir süre sonra ip kopar, düşersin.
    ///  - Çukur: içine düşersin (biraz can). Arkadaşın yukarı çeker ya da dayanıklılığınla tırmanırsın.
    /// Tuzak yakından görünür; eğilip yavaş yürüyen daha uzaktan fark eder.
    /// </summary>
    public class BearTrap : NetworkBehaviour
    {
        public static readonly List<BearTrap> All = new();

        public TrapKind kind = TrapKind.Bear;
        public float triggerRadius = 0.6f;
        public float snapDamage = 15f;
        public float seenStanding = 2.2f;
        public float seenCrouching = 5f;
        [Tooltip("İp tuzağında oyuncunun asılı kalacağı yükseklik")] public float hangHeight = 2.3f;
        [Tooltip("Çukurun derinliği")] public float pitDepth = 1.9f;
        public float pitRadius = 0.8f;

        [Tooltip("Kurulu hâl (yakından görünür)")] public GameObject openVisual;
        [Tooltip("Tetiklenmiş hâl")] public GameObject closedVisual;
        [Tooltip("Tetiklenince kaybolan örtü (çukurun yaprakları)")] public GameObject hideWhenSprung;

        public NetworkVariable<bool> Armed = new(true);
        /// <summary>Çukur: içindekiler çıkınca kapanır (delik dolar).</summary>
        public NetworkVariable<bool> Filled = new(false);
        float emptySince = -1f;

        Renderer[] openRenderers;
        bool shown = true;

        public Vector3 HangPoint => transform.position + Vector3.up * hangHeight;
        public Vector3 PitBottom => transform.position + Vector3.down * pitDepth;

        public override void OnNetworkSpawn()
        {
            All.Add(this);
            Armed.OnValueChanged += (_, __) => RefreshVisual();
            Filled.OnValueChanged += (_, __) => RefreshVisual();
            if (openVisual != null) openRenderers = openVisual.GetComponentsInChildren<Renderer>(true);
            RefreshVisual();
        }

        public override void OnNetworkDespawn()
        {
            All.Remove(this);
            if (kind == TrapKind.Pit) TerrainHoles.Restore(this);
        }

        void RefreshVisual()
        {
            bool open = kind == TrapKind.Pit ? !Armed.Value && !Filled.Value : !Armed.Value;
            if (openVisual != null) openVisual.SetActive(Armed.Value);
            if (closedVisual != null) closedVisual.SetActive(open);
            if (hideWhenSprung != null) hideWhenSprung.SetActive(!open);
            // Çukur açıkken arazide delik var (her istemcide); kapanınca delik dolar
            if (kind == TrapKind.Pit)
            {
                if (open) TerrainHoles.Open(this, transform.position, pitRadius + 0.3f);
                else TerrainHoles.Restore(this);
            }
        }

        public bool PitOpen => kind == TrapKind.Pit && !Armed.Value && !Filled.Value;

        /// <summary>Sunucu: açık çukura yürüyen de düşer; içinde kimse kalmayınca çukur kapanır.</summary>
        void TickOpenPit()
        {
            int inside = 0;
            foreach (var p in PlayerStats.All)
            {
                if (p == null) continue;
                if (p.Hold.Value == Restraint.InPit && p.HeldTrap == this) { inside++; continue; }
                if (!p.IsAlive || p.Hold.Value != Restraint.None) continue;
                var d = p.transform.position - transform.position;
                if (d.y > 0.6f) continue;
                d.y = 0f;
                if (d.magnitude > pitRadius) continue;
                p.ServerPit(this);
                p.Damage(5f);
                inside++;
            }
            if (inside > 0) { emptySince = -1f; return; }
            if (emptySince < 0f) emptySince = Time.time;
            if (Time.time - emptySince > 1.5f) Filled.Value = true;
        }

        void Update()
        {
            if (IsServer && Armed.Value) CheckStep();
            else if (IsServer && PitOpen) TickOpenPit();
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
                if (d.magnitude > (kind == TrapKind.Pit ? pitRadius : triggerRadius)) continue;
                Spring(p);
                return;
            }
        }

        void Spring(PlayerStats p)
        {
            Armed.Value = false;
            switch (kind)
            {
                case TrapKind.Bear:
                    p.ServerTrap(this);
                    p.Damage(snapDamage);
                    NoiseEvents.Emit(transform.position, 45f, p);
                    break;
                case TrapKind.Snare:
                    p.ServerHang(this);
                    NoiseEvents.Emit(transform.position, 30f, p);
                    break;
                case TrapKind.Pit:
                    p.ServerPit(this);
                    p.Damage(10f);
                    NoiseEvents.Emit(transform.position, 25f, p);
                    break;
            }
            SpringRpc(p.OwnerClientId, (byte)kind);
        }

        [Rpc(SendTo.Everyone)]
        void SpringRpc(ulong victim, byte k)
        {
            var kindNow = (TrapKind)k;
            GameAudio.Play(kindNow == TrapKind.Bear ? "snap" : kindNow == TrapKind.Snare ? "rustle" : "thud", transform.position, 1f, 0.05f);
            GameAudio.Play("scream", transform.position + Vector3.up, 0.9f, 0.1f);
            var at = transform.position + Vector3.up * 0.2f;
            FxManager.EmitAt(FxManager.Burst.RingGround, transform.position + Vector3.up * 0.05f);
            switch (kindNow)
            {
                case TrapKind.Bear:
                    FxManager.Emit(FxManager.Burst.Sparks, at, 18);
                    FxManager.Emit(FxManager.Burst.Blood, at + Vector3.up * 0.2f, 14);
                    FxManager.Emit(FxManager.Burst.Leaves, at, 14);
                    if (closedVisual != null) StartCoroutine(Pop(closedVisual.transform));
                    break;
                case TrapKind.Snare:
                    FxManager.Emit(FxManager.Burst.Leaves, at, 26);
                    FxManager.Emit(FxManager.Burst.Dust, at, 6);
                    FxManager.Emit(FxManager.Burst.Leaves, HangPoint + Vector3.up * 1.5f, 20);
                    break;
                case TrapKind.Pit:
                    FxManager.Emit(FxManager.Burst.Dust, at, 18);
                    FxManager.Emit(FxManager.Burst.Smoke, at, 6);
                    FxManager.Emit(FxManager.Burst.Leaves, at + Vector3.up * 0.4f, 30);
                    FxManager.Emit(FxManager.Burst.Blood, PitBottom + Vector3.up * 0.5f, 8);
                    break;
            }
            var nm = NetworkManager;
            if (nm != null && nm.LocalClientId == victim)
                nm.LocalClient?.PlayerObject?.GetComponent<PlayerController>()?.AddShake(0.6f);
        }

        /// <summary>Kapanan çenenin "şak" diye büyüyüp yerine oturması.</summary>
        System.Collections.IEnumerator Pop(Transform t)
        {
            var baseScale = t.localScale;
            for (float k = 0f; k < 1f; k += Time.deltaTime / 0.25f)
            {
                t.localScale = baseScale * Mathf.LerpUnclamped(0.4f, 1f, Ease.OutBack(k));
                yield return null;
            }
            t.localScale = baseScale;
        }

        /// <summary>İstemci: tuzak ancak yakından (eğilince daha uzaktan) görünür.</summary>
        void UpdateVisibility()
        {
            if (openRenderers == null || !Armed.Value) return;
            bool show;
            var nm = NetworkManager;
            var me = nm != null ? nm.LocalClient?.PlayerObject : null;
            if (me != null)
            {
                var ctrl = me.GetComponent<PlayerController>();
                float range = ctrl != null && ctrl.IsCrouching ? seenCrouching : seenStanding;
                show = (me.transform.position - transform.position).sqrMagnitude < range * range;
            }
            else show = true;
            if (show == shown) return;
            shown = show;
            foreach (var r in openRenderers) if (r != null) r.enabled = show;
        }
    }

    /// <summary>Çukurlar için arazide geçici delikler. Oyun bitince/çukur kaybolunca eski hâline döner.</summary>
    public static class TerrainHoles
    {
        struct Patch { public int x, y; public bool[,] original; }
        static readonly Dictionary<BearTrap, Patch> patches = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Init() => Application.quitting += RestoreAll;

        public static void Open(BearTrap owner, Vector3 center, float radius)
        {
            if (patches.ContainsKey(owner)) return;
            var t = Terrain.activeTerrain;
            if (t == null) return;
            var td = t.terrainData;
            int res = td.holesResolution;
            var tp = t.transform.position;
            int cx = Mathf.RoundToInt((center.x - tp.x) / td.size.x * res);
            int cz = Mathf.RoundToInt((center.z - tp.z) / td.size.z * res);
            int r = Mathf.CeilToInt(radius / td.size.x * res);
            int x0 = Mathf.Clamp(cx - r, 0, res - 1), z0 = Mathf.Clamp(cz - r, 0, res - 1);
            int w = Mathf.Clamp(cx + r, 0, res - 1) - x0 + 1, h = Mathf.Clamp(cz + r, 0, res - 1) - z0 + 1;
            var original = td.GetHoles(x0, z0, w, h);
            var holes = (bool[,])original.Clone();
            for (int z = 0; z < h; z++)
                for (int x = 0; x < w; x++)
                {
                    float wx = tp.x + (x0 + x + 0.5f) / res * td.size.x, wz = tp.z + (z0 + z + 0.5f) / res * td.size.z;
                    if (new Vector2(wx - center.x, wz - center.z).magnitude <= radius) holes[z, x] = false;
                }
            td.SetHoles(x0, z0, holes);
            patches[owner] = new Patch { x = x0, y = z0, original = original };
        }

        public static void Restore(BearTrap owner)
        {
            if (!patches.TryGetValue(owner, out var p)) return;
            var t = Terrain.activeTerrain;
            if (t != null) t.terrainData.SetHoles(p.x, p.y, p.original);
            patches.Remove(owner);
        }

        public static void RestoreAll()
        {
            foreach (var k in new List<BearTrap>(patches.Keys)) Restore(k);
        }
    }
}
