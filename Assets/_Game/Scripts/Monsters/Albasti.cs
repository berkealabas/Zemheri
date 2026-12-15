using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace ForestSurvival
{
    /// <summary>
    /// ALBASTI: görünmez, kızıl saçlı kadın. Takımdan ayrı kalan (en yakın arkadaşına 14 m'den uzak) oyuncunun
    /// "yalnızlığı" dolar. Yarıyı geçince arkasında, sisin içinde bir an belirir; dolunca göğsüne çöküp onu yere serer.
    /// Demir çivi taşıyana dokunamaz (bir kez korkup kaçar). Arkadaşının yanına dönen kurtulur.
    /// </summary>
    public class Albasti : Monster
    {
        public float aloneDistance = 14f;
        [Tooltip("Tek başına bu kadar saniyede saldırır")] public float fillSeconds = 24f;
        public float drainSeconds = 5f;
        public NetworkVariable<bool> Shown = new(false);

        readonly Dictionary<ulong, float> lone = new();
        PlayerStats shownFor;
        float showUntil, nextGrowl;
        Renderer[] rends;

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            rends = GetComponentsInChildren<Renderer>(true);
            Shown.OnValueChanged += (_, v) => Apply(v);
            Apply(Shown.Value);
        }

        void Apply(bool v) { if (rends != null) foreach (var r in rends) r.enabled = v; }

        protected override void LateUpdate() { } // süzülür; yürüme sallantısı yok

        static float NearestMate(PlayerStats p)
        {
            float best = float.MaxValue;
            foreach (var o in PlayerStats.All)
            {
                if (o == p || o == null || o.State.Value == PlayerState.Dead) continue;
                best = Mathf.Min(best, Vector3.Distance(o.transform.position, p.transform.position));
            }
            return best;
        }

        void Update()
        {
            if (!IsServer) return;
            float dt = Time.deltaTime;
            bool solo = PlayerStats.All.Count <= 1;
            PlayerStats worst = null; float worstV = 0f;
            foreach (var p in PlayerStats.All)
            {
                if (p == null) continue;
                lone.TryGetValue(p.OwnerClientId, out float v);
                bool eligible = p.IsAlive && p.Hold.Value == Restraint.None;
                bool alone = eligible && NearestMate(p) > aloneDistance;
                float gain = (solo ? 0.45f : 1f) * (p.HasIron.Value ? 0.6f : 1f);
                v = alone ? v + dt / fillSeconds * gain : Mathf.Max(0f, v - dt / drainSeconds);
                if (!eligible) v = Mathf.Max(0f, v - dt / drainSeconds);
                lone[p.OwnerClientId] = v;
                if (Mathf.Abs(p.Dread.Value - v) > 0.02f) p.Dread.Value = v;
                if (v > worstV) { worstV = v; worst = p; }
                if (v >= 1f) Strike(p);
            }

            // Yarıyı geçen yalnız oyuncunun arkasında bir an belir
            if (worst != null && worstV > 0.55f && Time.time > showUntil + 6f)
            {
                var cam = worst.GetComponent<PlayerController>();
                var look = cam != null ? cam.LookDir.Value : worst.transform.forward; look.y = 0; look.Normalize();
                var pos = worst.transform.position - look * Random.Range(10f, 13f) + Vector3.Cross(Vector3.up, look) * Random.Range(-3f, 3f);
                pos.y = GroundY(pos);
                transform.position = pos;
                transform.rotation = Quaternion.LookRotation(Flat(worst.transform.position - pos));
                Shown.Value = true; shownFor = worst; showUntil = Time.time + 2.2f;
                SoundRpc("whisper", 1f);
            }
            if (Shown.Value && Time.time > showUntil) Shown.Value = false;
        }

        static Vector3 Flat(Vector3 v) { v.y = 0; return v.sqrMagnitude < 0.001f ? Vector3.forward : v; }

        void Strike(PlayerStats p)
        {
            lone[p.OwnerClientId] = 0.25f;
            var pos = p.transform.position + p.transform.forward * 0.8f; pos.y = GroundY(pos);
            transform.position = pos;
            transform.rotation = Quaternion.LookRotation(Flat(p.transform.position - pos));
            Shown.Value = true; showUntil = Time.time + 1.5f;
            if (p.HasIron.Value)
            {
                p.HasIron.Value = false; // çivi kırıldı
                SoundRpc("shriek", 1f);
                BurstRpc(FxManager.Burst.Sparks, p.transform.position + Vector3.up * 1.2f, 25);
                AnnounceRpc($"Albastı {p.DisplayName} oyuncusuna çöktü ama DEMİR'den korkup kaçtı! (Çivi kırıldı)");
                return;
            }
            p.Damage(9999f);
            SoundRpc("shriek", 0.9f);
            BurstRpc(FxManager.Burst.Blood, p.transform.position + Vector3.up * 1f, 18);
            AnnounceRpc($"Albastı yalnız kalan {p.DisplayName} oyuncusunun göğsüne çöktü! Kaldırın onu — ve AYRILMAYIN!");
        }

        [Rpc(SendTo.Everyone)]
        void AnnounceRpc(string message) => GameHUD.Toast(message);

        public override void ServerHit(PlayerStats attacker) { } // görünmeze vurulmaz
    }
}
