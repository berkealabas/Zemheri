using Unity.Netcode;
using UnityEngine;

namespace ForestSurvival
{
    /// <summary>
    /// KARAKONCOLOS: arkadaşının kılığına girip seni adınla çağırır. Ayrı düşen bir oyuncuya, takımdan birinin
    /// kılığında sisin içinde görünür ve "Buraya gel!" der (ekranda o arkadaşın ikinci bir işareti belirir).
    /// Yanına gidersen asıl yüzünü gösterip seni yere serer. Fenerle ona 1 sn tutarsan çığlık atıp kaçar.
    /// </summary>
    public class Karakoncolos : Monster
    {
        public float callEvery = 38f;
        public float revealRange = 3.2f;
        public float lureSeconds = 28f;
        public float lightToFlee = 1.0f;

        /// <summary>Taklit edilen oyuncu (ulong.MaxValue: gizli).</summary>
        public NetworkVariable<ulong> Mimic = new(ulong.MaxValue);
        public NetworkVariable<bool> Revealed = new(false);

        // Sadece hedef oyuncunun ekranındaki sahte işaret
        public static bool FakeActive; public static Vector3 FakePos; public static string FakeName = "";
        public static Karakoncolos Instance;

        PlayerStats target;
        float nextCall, lureUntil, lit, revealUntil;
        GameObject disguise;
        Renderer[] realRends;

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            Instance = this;
            realRends = visual != null ? visual.GetComponentsInChildren<Renderer>(true) : GetComponentsInChildren<Renderer>(true);
            Mimic.OnValueChanged += (_, __) => RefreshLook();
            Revealed.OnValueChanged += (_, __) => RefreshLook();
            RefreshLook();
            if (IsServer) nextCall = Time.time + Random.Range(20f, 35f);
        }

        public override void OnNetworkDespawn()
        {
            base.OnNetworkDespawn();
            if (Instance == this) { Instance = null; FakeActive = false; }
        }

        protected override void LateUpdate() { if (Revealed.Value) base.LateUpdate(); }

        void RefreshLook()
        {
            bool hidden = Mimic.Value == ulong.MaxValue && !Revealed.Value;
            bool disguised = Mimic.Value != ulong.MaxValue && !Revealed.Value;
            foreach (var r in realRends) if (r != null) r.enabled = Revealed.Value;
            var col = GetComponent<Collider>(); if (col != null) col.enabled = !hidden;
            if (disguise != null) { Destroy(disguise); disguise = null; }
            if (disguised)
            {
                PlayerStats src = null;
                foreach (var p in PlayerStats.All) if (p.OwnerClientId == Mimic.Value) src = p;
                var body = src != null ? src.transform.Find("Body") : null;
                if (body != null)
                {
                    disguise = Instantiate(body.gameObject, transform);
                    disguise.transform.localPosition = body.localPosition; disguise.transform.localRotation = Quaternion.identity;
                    foreach (var c in disguise.GetComponentsInChildren<Collider>()) Destroy(c);
                    foreach (var r in disguise.GetComponentsInChildren<Renderer>()) r.enabled = true;
                }
            }
            if (hidden && IsLocalTarget()) FakeActive = false;
        }

        bool IsLocalTarget() => NetworkManager.Singleton != null && TargetClient.Value == NetworkManager.Singleton.LocalClientId;
        public NetworkVariable<ulong> TargetClient = new(ulong.MaxValue);

        void Update()
        {
            // İstemci: sahte işaret sadece hedefin ekranında
            if (IsSpawned && IsLocalTarget() && Mimic.Value != ulong.MaxValue && !Revealed.Value)
            {
                FakeActive = true; FakePos = transform.position;
                foreach (var p in PlayerStats.All) if (p.OwnerClientId == Mimic.Value) FakeName = p.DisplayName;
            }
            else if (FakeActive && (!IsLocalTarget() || Mimic.Value == ulong.MaxValue)) FakeActive = false;

            if (!IsServer) return;

            if (Revealed.Value)
            {
                if (Time.time > revealUntil) Vanish(Random.Range(30f, 45f));
                return;
            }

            if (Mimic.Value == ulong.MaxValue)
            {
                if (Time.time < nextCall) return;
                if (!PickLure()) nextCall = Time.time + 8f;
                return;
            }

            // Tuzak kuruldu: hedef yaklaştı mı, biri fener tuttu mu?
            if (target == null || !target.IsAlive) { Vanish(15f); return; }
            var tp = target.transform.position;
            FaceTowards(tp);
            if (Vector3.Distance(Flat(tp), Flat(transform.position)) <= revealRange) { Reveal(); return; }
            lit = Lit() ? lit + Time.deltaTime : Mathf.Max(0f, lit - Time.deltaTime);
            if (lit >= lightToFlee)
            {
                Revealed.Value = true; revealUntil = Time.time + 1.2f;
                SoundRpc("shriek", 1f);
                BurstRpc(FxManager.Burst.Smoke, transform.position + Vector3.up, 20);
                AnnounceRpc("Işık vurunca sahte arkadaş çığlık atıp kaçtı: KARAKONCOLOS!");
                return;
            }
            if (Time.time > lureUntil) Vanish(Random.Range(20f, 30f));
        }

        static Vector3 Flat(Vector3 v) { v.y = 0; return v; }

        bool Lit()
        {
            var me = transform.position + Vector3.up * 1.2f;
            foreach (var p in PlayerStats.All)
            {
                if (p == null || !p.IsAlive) continue;
                var c = p.GetComponent<PlayerController>();
                if (c == null || !c.FlashlightOn.Value) continue;
                var to = me - c.EyePosition;
                if (to.magnitude > 22f || Vector3.Angle(c.LookDir.Value, to) > 10f) continue;
                return true;
            }
            return false;
        }

        bool PickLure()
        {
            PlayerStats best = null; float bestD = 0f;
            foreach (var p in PlayerStats.All)
            {
                if (p == null || !p.IsAlive || p.Hold.Value != Restraint.None) continue;
                float d = float.MaxValue;
                foreach (var o in PlayerStats.All) if (o != p && o.State.Value != PlayerState.Dead) d = Mathf.Min(d, Vector3.Distance(o.transform.position, p.transform.position));
                if (PlayerStats.All.Count <= 1) d = 30f;
                if (d > 9f && d > bestD) { bestD = d; best = p; }
            }
            if (best == null) return false;
            // Taklit: başka bir oyuncu (tek başınaysan kendin)
            PlayerStats mimic = best;
            foreach (var o in PlayerStats.All) if (o != best && o.State.Value != PlayerState.Dead) { mimic = o; break; }
            var c = best.GetComponent<PlayerController>();
            var look = c != null ? c.LookDir.Value : best.transform.forward; look.y = 0; look.Normalize();
            var dir = Quaternion.Euler(0, Random.Range(-70f, 70f), 0) * look;
            var pos = best.transform.position + dir * Random.Range(17f, 22f); pos.y = GroundY(pos);
            transform.position = pos;
            target = best;
            TargetClient.Value = best.OwnerClientId;
            Mimic.Value = mimic.OwnerClientId;
            lureUntil = Time.time + lureSeconds; lit = 0f;
            string who = mimic == best ? "Tanıdık bir ses" : mimic.DisplayName;
            CallRpc(who, best.DisplayName, RpcTarget.Single(best.OwnerClientId, RpcTargetUse.Temp));
            return true;
        }

        [Rpc(SendTo.SpecifiedInParams)]
        void CallRpc(string who, string victim, RpcParams p = default)
        {
            GameHUD.Toast($"{who}: \"{victim}! Buraya gel, bir şey buldum!\"");
            GameAudio.Play("whisper", transform.position, 1f, 0.05f);
        }

        void Reveal()
        {
            Revealed.Value = true; revealUntil = Time.time + 2f;
            SoundRpc("shriek", 1f);
            if (target != null)
            {
                target.Damage(9999f);
                BurstRpc(FxManager.Burst.Blood, target.transform.position + Vector3.up, 20);
                AnnounceRpc($"{target.DisplayName} sahte bir arkadaşın çağrısına gitti... KARAKONCOLOS onu yere serdi!");
            }
        }

        void Vanish(float cooldown)
        {
            Revealed.Value = false; Mimic.Value = ulong.MaxValue; TargetClient.Value = ulong.MaxValue;
            target = null; nextCall = Time.time + cooldown;
            var far = new Vector3(0, -50f, 0); transform.position = far; // görünmezken uzakta
        }

        [Rpc(SendTo.Everyone)]
        void AnnounceRpc(string message) => GameHUD.Toast(message);

        public override void ServerHit(PlayerStats attacker)
        {
            if (Mimic.Value != ulong.MaxValue && !Revealed.Value) { Revealed.Value = true; revealUntil = Time.time + 1.2f; SoundRpc("shriek", 1f); AnnounceRpc("Vurulan 'arkadaş' gerçek değildi: KARAKONCOLOS!"); }
        }
    }
}
